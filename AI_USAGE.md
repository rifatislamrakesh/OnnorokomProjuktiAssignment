# AI Usage Notes

This project was a combined effort between me and **Gemini / Antigravity**, with me supervising the design, code, and verification throughout.

## How We Worked Together

1. **My PoC & Problem Identification:** I first read through the brief carefully, identified the core engineering risks (gap-free 10-digit receipt numbers, concurrent payments/reversals on the same student across multiple instances, immutable course fees, Asia/Dhaka day boundaries, and reversal branch attribution), asked targeted questions, and put together the initial .NET 8 + Dapper + PostgreSQL proof of concept.
2. **Polishing & Flaw-Hunting Together:** I used AI to review my PoC against every requirement in the brief, challenge weak spots in my initial ideas, and think ahead about future edge cases (like multi-instance startup DDL races, case-insensitive duplicate names, URI parsing edge cases, and branch code allocation wraparound).
3. **Building & Testing Under Supervision:** AI helped finish the remaining backend fixes, build the React 18 frontend, and write automated end-to-end and concurrency load tests (`load-test/load-test.mjs`). I supervised each step, ran live checks against PostgreSQL and the browser, and reviewed every change before accepting it.

## Where AI Helped Improve My Initial Ideas

- Hardening `Database/Schema.sql` with check constraints, case-insensitive unique indexes, and `pg_advisory_xact_lock` in `SchemaInitializer` so multiple instances starting together don't collide.
- Designing a multi-scenario concurrency/load test script to actually prove zero receipt gaps, zero overpayments, and `409` reversal behavior under parallel load instead of assuming the SQL locks worked.

## Mistakes AI Made & How I Caught Them

1. **Missing & stubbed endpoints + duplicated code:**
   During backend generation, `StudentService` and `ReportService` were created (and report queries were even duplicated inside `BranchService`), yet `StudentsController` was missing completely and `BranchesController`'s `/collections` and `/due-report` endpoints were left as empty `return Ok();` stubs. I caught this by verifying every endpoint in the brief with live HTTP requests (`404` on `/students`, empty `200` on reports), then wired up the controllers and removed the duplicate methods.

2. **Concurrent `Idempotency-Key` race on double-clicks:**
   AI initially checked `FindPaymentByIdempotencyKeyAsync` and `FindReversalByIdempotencyKeyAsync` *before* acquiring the `students FOR UPDATE` lock. When we tested two simultaneous requests with the same `Idempotency-Key` (one paying the exact remaining due, and another reversing the same payment), the second request raced past the check before the first committed and failed with `422` / `409` instead of returning the idempotent `201`. Caught this with parallel same-key tests and fixed it by moving the lookup *after* acquiring the student lock.

3. **Live collection cache race & historical `is_reversed` mutation:**
   AI cached every daily collection report (including today's live report) in Redis for 2 minutes and joined `payment_reversals` without an end-of-day cutoff. Checking the historical immutability requirement revealed two problems: today's live cash report could serve stale totals under concurrent load, and reversing yesterday's payment today flipped `isReversed` from `false` to `true` on yesterday's report. Fixed by scoping `LEFT JOIN payment_reversals` to `r.reversed_at < @EndUtc` and only caching completed past days.

4. **Edge-case `500` errors & small inconsistencies:**
   Overlong strings (exceeding `VARCHAR` limits) and a `null` entry inside `courses` caused unhandled `500` errors instead of `400`, bare time-only `receivedAt` inputs like `"10:30"` silently fell back to the server's local date, and the first frontend draft used a different package name than the backend. I caught these during negative-input testing and final review, added strict length/null/ISO-8601 validation, and aligned the frontend naming with `StudentCourseManagementSystem`.
