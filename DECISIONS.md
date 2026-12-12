# Design Decisions & Trade-offs

Before writing the full application, I broke down the brief to spot the real failure points (receipt gaps on rollback, concurrent cashiers hitting the same student across multiple instances, historical reports shifting after reversals, timezone drift) and built an initial .NET 8 + Dapper + PostgreSQL proof of concept. From there, I worked closely with AI to pressure-test my assumptions, catch flaws in the early design, and think through edge cases that could break later in production.

Below are the decisions we settled on where the brief was open-ended, the trade-offs involved, and what I would change for production.

---

## 1. 10-Digit Receipt Numbers Without Gaps

- **Decision:** Each branch has a unique 3-digit numeric code (`001`–`999`, entered by admin or auto-assigned). Every receipt number is 10 digits: `BBB` (3-digit branch code) + `NNNNNNN` (7-digit zero-padded sequence), e.g., `0010000001`, `0010000002`.
- **Why not a PostgreSQL `SEQUENCE`?** PostgreSQL's `nextval()` does not roll back when a transaction aborts. If a payment fails validation, violates due limits, or drops mid-flight, a sequence leaves a permanent gap — which the brief explicitly flags as an audit red flag.
- **How it works instead:** A dedicated `branch_receipt_counters(branch_id, last_number)` table holds one counter row per branch. Inside the payment transaction, only *after* all validation and due checks pass, we execute `UPDATE branch_receipt_counters SET last_number = last_number + 1 WHERE branch_id = @BranchId RETURNING last_number` and insert the payment row in the same transaction. If anything fails before commit, the counter rolls back cleanly — zero gaps and zero duplicates, even across multiple backend instances.
- **Edge cases we thought ahead for:**
  - If someone manually creates branch code `999` early on, `MAX(code) + 1` would wrongly block auto-creating new branches. So when `MAX + 1 > 999`, `BranchService` falls back to finding the lowest unused code in `1..999`.
  - Added explicit guards if a counter row is ever uninitialized (`<= 0`) or hits `chk_receipt_counter_range` (`9,999,999`).
- **Trade-off:** One counter row per branch serializes concurrent commits *within the same branch*. Keeping the counter update as the very last step before `INSERT INTO payments` keeps that lock window tiny (our load test still sustained ~227 req/s locally).

---

## 2. Same-Student Concurrency & Multi-Instance Safety

- **Decision:** Both `TakePaymentAsync` and `ReversePaymentAsync` acquire a PostgreSQL row lock on the student first: `SELECT ... FROM students WHERE id = @StudentId FOR UPDATE`.
- **Why PostgreSQL row locks instead of in-memory locks or `NOWAIT`?**
  - Because production runs multiple app instances, in-process locks (`SemaphoreSlim`, `lock`) would only protect a single instance.
  - Waiting on `FOR UPDATE` (instead of failing immediately with `NOWAIT` / a Redis lock) means if two cashiers submit payments for the same student at the exact same instant, the second transaction sees the committed balance and cleanly returns `422` if it now exceeds due — matching the spec's `422` contract rather than throwing an unexpected lock error.
- **Deadlock prevention:** Both payment and reversal flows lock `students(id)` *first*, before touching `branch_receipt_counters` or `payments`, so circular waits cannot occur.
- **Startup safety:** `SchemaInitializer` wraps table creation in `pg_advisory_xact_lock`, so multiple instances starting simultaneously on a fresh database will not race on DDL.

---

## 3. What Goes Into Redis (and Why)

We kept PostgreSQL as the strict source of truth for money and locking, and used Redis selectively where caching actually helps without risking financial inconsistency (with automatic fallback to PostgreSQL if Redis is down):

1. **Read-heavy setup data (`branches:all`, `programs:all`, 5-minute TTL):** Fetched on every page load for dropdowns and setup views, rarely changed, and invalidated immediately on branch creation, program creation, or course fee updates.
2. **Completed past-day collection reports (`collections:{branchId}:{date}`, 5-minute TTL):** Only dates strictly before today (in `Asia/Dhaka`) are cached. They are invalidated if a cashier enters a backdated payment with `receivedAt` on that past day.
   - **Why today's collection report is NOT cached:** During initial review, we realized caching today's live report introduces a classic cache-aside race under heavy traffic — a read starting right before a payment commits can write stale totals into Redis after cache invalidation. Reading today directly from PostgreSQL ensures end-of-day cash reconciliation is always exact.
3. **Idempotency fast path (`idem:payment:{studentId}:{key}` and `idem:reversal:{paymentId}:{key}`, 10-minute TTL):** Quickly answers repeated double-click or retry requests while PostgreSQL's `UNIQUE(idempotency_key)` constraint remains the authoritative guard.

---

## 4. Discount Math, Fee Snapshots & Repeat Enrollments

- **Whole Taka & rounding:** All money columns are `BIGINT` (`long` in C#). `discount_percent` is `NUMERIC(5, 2)` validated between `0` and `100` (at most 2 decimal places). Discount is calculated in `decimal` with `MidpointRounding.AwayFromZero` so exact `.5` always rounds up (`87.5 -> 88`, `86.5 -> 87`).
- **Immutable course fees after enrollment:** At enrollment time, `students` saves `total_fee`, `discount_percent`, `discount_amount`, and `total_payable`, and `student_courses` snapshots `course_name` and `fee_at_enrollment`. Calling `PATCH /courses/{courseId}` only updates `courses.fee` for future enrollments.
- **Non-unique mobile numbers:** Alumni from earlier batches can enroll in new programs/batches with a discount, so `students.mobile` is indexed for fast search but deliberately not `UNIQUE`.
- **Case-insensitive naming:** Added functional unique indexes on `LOWER(name)` for branches, programs, and `(program_id, LOWER(name))` for courses so concurrent requests cannot sneak in `"Web Dev"` and `"web dev"` as duplicates.

---

## 5. Payments, Reversals & Immutable Daily Reports

- **Cross-branch payments & reversal attribution:** `students.branch_id` records the enrollment branch, while `payments.branch_id` records the counter that collected cash. Reversals always copy `payments.branch_id` (the original payment's branch) and record `reversed_at = NOW()`.
- **Append-only ledger:** No `PUT`, `PATCH`, or `DELETE` endpoints exist for payments, and foreign keys use `ON DELETE RESTRICT`. Reversed payment rows remain intact so their receipt numbers can never be reused.
- **True historical report immutability:**
  - Payments count on their `received_at` Bangladesh date; reversals count on their `reversed_at` Bangladesh date under the original payment's branch.
  - When building `DailyCollectionReport`, `is_reversed` joins `payment_reversals` with `r.reversed_at < @EndUtc`. That way, reversing yesterday's payment today does not change yesterday's report at all — not the totals, not the counts, and not even the row status flag.

---

## 6. Timezone Rules (`Asia/Dhaka`, UTC+6)

- PostgreSQL stores all timestamps as `TIMESTAMPTZ` (UTC).
- `BangladeshTimeHelper` computes day ranges explicitly using a fixed `UTC+6` offset so the server's OS timezone never shifts a day boundary.
- `receivedAt` requires a valid ISO-8601 date/datetime (rejecting bare time-only strings like `"10:30"` that could silently pick up server local date). Inputs without an explicit offset are interpreted as Bangladesh time (`+06:00`), and future timestamps are rejected with `400`.
- The React frontend formats every displayed date/time and computes "Today" using `Intl.DateTimeFormat(..., { timeZone: 'Asia/Dhaka' })`, independent of the cashier's OS timezone.

---

## 7. Double-Click Protection (Frontend + Backend)

- **Frontend:** Both "Take Payment" and "Reverse" guard against rapid double-clicks with a synchronous `useRef` lock (blocks clicks within the same tick before React re-renders) plus disabled buttons while submitting, and send a stable `Idempotency-Key` UUID per attempt.
- **Backend:** Inside `TakePaymentAsync` and `ReversePaymentAsync`, the `Idempotency-Key` lookup runs *after* acquiring `students FOR UPDATE`. Even if two identical requests arrive simultaneously in flight, the second waits for the first to commit and then returns the exact same `201` result instead of tripping a false `422` or `409`.

---

## 8. Why Dapper Instead of EF Core

Most of the critical logic here relies on exact PostgreSQL concurrency semantics (`FOR UPDATE`, `UPDATE ... RETURNING`, `LOCK TABLE`, and aggregate joins). Using Dapper with explicit SQL made the locking order and generated queries completely transparent and easy to verify under load.

---

## 9. Bonus: Branch Due Report API Design

- **Endpoint:** `GET /branches/{branchId}/due-report`
- **How it calculates due:** Groups all students enrolled in `branchId` by program, summing `total_payable` and subtracting all non-reversed payments made by those students across *any* branch (since a student enrolled at one branch can pay installments at another).

---

## 10. What I Would Change for Production

1. **Authentication & audit trail:** Add cashier/admin accounts with role-based access, tie cashiers to their branch, and store `created_by` / `reversed_by` user IDs on payments and reversals.
2. **Versioned DB migrations:** Move from startup `Schema.sql` execution to forward-only migrations (DbUp or Flyway) run in CI/CD.
3. **Pagination & search scaling:** Add pagination to `GET /students` and PostgreSQL `pg_trgm` GIN indexes on `students(name)` and `students(mobile)` so substring search stays fast at tens of thousands of rows.
4. **Payload hashing on `Idempotency-Key`:** Store a hash of the request payload alongside the key so reusing the same key with a different amount or branch returns `422`/`409` instead of replaying the earlier payment.
5. **Security, pooling & observability:** Lock CORS down to allowed frontend origins, add rate limiting, structured logging (Serilog + OpenTelemetry), alerts on lock waits and receipt sequence usage, and PgBouncer in front of PostgreSQL for multi-instance deployments.
