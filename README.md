# Student Course Management System (Student Fee & Due Ledger)

Full-stack fee management and due ledger application built for a multi-branch IT training institute.

- **Backend:** C# / .NET 8 (ASP.NET Core Web API + Dapper + Npgsql + StackExchange.Redis)
- **Database:** PostgreSQL
- **Cache:** Redis
- **Frontend:** React 18 (Vite)

The system was designed around the hardest ledger requirements from the brief — gap-free 10-digit branch receipts, multi-instance concurrency control per student, immutable enrollment fee snapshots, Bangladesh timezone (`Asia/Dhaka`, UTC+6) reporting boundaries, and non-destructive reversals — and then verified under concurrent load tests to catch edge cases early.

---

## Project Structure

```text
.
├── backend/
│   └── StudentCourseManagementSystem/   # .NET 8 Web API + PostgreSQL schema
├── frontend/                            # React 18 UI (Vite)
├── load-test/
│   └── load-test.mjs                    # Concurrency & load test script (Node 18+)
├── README.md
├── DECISIONS.md
└── AI_USAGE.md
```

---

## Prerequisites

- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- [PostgreSQL](https://www.postgresql.org/download/) (14+ recommended)
- [Redis](https://redis.io/) (local service; the backend also degrades gracefully to PostgreSQL if Redis is down, though Redis should be running locally for caching)
- [Node.js 18+](https://nodejs.org/) and npm (for the React frontend and load test)

---

## Running the App

### 1. Start PostgreSQL and Redis

Make sure PostgreSQL is running. You do **not** need to create the database or tables manually — on first startup, the backend checks whether the target database exists, creates it if missing, and applies `Database/Schema.sql` automatically inside a PostgreSQL advisory lock (safe even if multiple instances boot together).

Start your local Redis server on port `6379` (for example `redis-server` on Linux/macOS/WSL, or the Memurai / Redis service on Windows). If Redis is not running, the backend logs a warning and continues working directly against PostgreSQL.

### 2. Run the Backend (`http://localhost:8080`)

PostgreSQL and Redis connections can be configured via environment variables:

- `DATABASE_URL` — accepts either a URI (`postgresql://postgres:123@localhost:5432/student_course_management_system`) or a standard Npgsql key-value connection string (`Host=localhost;Port=5432;Database=student_course_management_system;Username=postgres;Password=123`).
- `REDIS_URL` — accepts either `redis://localhost:6379` (also `rediss://`) or `localhost:6379`.
- `AUTO_INIT_SCHEMA` — optional; set to `false` if you prefer to run `Database/Schema.sql` manually instead of auto-initializing on boot.

**PowerShell (Windows):**

```powershell
$env:DATABASE_URL="postgresql://postgres:123@localhost:5432/student_course_management_system"
$env:REDIS_URL="redis://localhost:6379"

cd backend/StudentCourseManagementSystem/StudentCourseManagementSystem
dotnet run
```

**Bash (Linux / macOS):**

```bash
export DATABASE_URL="postgresql://postgres:123@localhost:5432/student_course_management_system"
export REDIS_URL="redis://localhost:6379"

cd backend/StudentCourseManagementSystem/StudentCourseManagementSystem
dotnet run
```

The API runs on `http://localhost:8080` by default (Swagger UI: `http://localhost:8080/swagger`, health check: `http://localhost:8080/health`).

### 3. Run the Frontend (`http://localhost:5173`)

```bash
cd frontend
cp .env.example .env
npm install
npm run dev
```

To point the frontend to a different backend URL, set `VITE_API_BASE_URL` in `frontend/.env` (defaults to `http://localhost:8080`):

```env
VITE_API_BASE_URL=http://localhost:8080
```

Open `http://localhost:5173` in your browser. Start in **Setup (Admin)** to create a branch and a program with courses, select your active cashier branch from the top dropdown, and then use **Admission**, **Students**, **Student Details**, **Daily Collection**, and **Branch Due Report** directly from the UI.

---

## API Endpoints

| Method | Path | Purpose |
|---|---|---|
| `POST` | `/branches` | Create a branch (auto-assigns 3-digit code if omitted) |
| `GET` | `/branches` | List all branches |
| `POST` | `/programs` | Create a program with one or more courses |
| `GET` | `/programs` | List all programs with courses and current fees |
| `PATCH` | `/courses/{courseId}` | Update a course's fee (future enrollments only) |
| `POST` | `/students` | Enroll a student in selected courses with optional discount % |
| `GET` | `/students?search=` | List all students with payable, paid, and due (searchable by name/mobile) |
| `GET` | `/students/{studentId}` | Full student ledger (course fee snapshots, payments, reversals, due) |
| `POST` | `/students/{studentId}/payments` | Record a payment (supports `Idempotency-Key` header) |
| `POST` | `/payments/{paymentId}/reversal` | Reverse a payment with a reason (supports `Idempotency-Key` header) |
| `GET` | `/branches/{branchId}/collections?date=YYYY-MM-DD` | Daily collection report in `Asia/Dhaka` (UTC+6) |
| `GET` | `/branches/{branchId}/due-report` | *(Bonus)* Total due of students enrolled in a branch, grouped by program |
| `GET` | `/health` | Check PostgreSQL and Redis connectivity |

---

## Running the Load & Concurrency Test (Bonus)

With the backend running on `http://localhost:8080`, run:

```bash
node load-test/load-test.mjs
```

You can target another URL with `API_BASE_URL=http://localhost:8080 node load-test/load-test.mjs`.

The script has zero external dependencies (uses Node's built-in `fetch`) and exercises four scenarios against fresh branches and students:
1. **Payment burst:** 240 concurrent payments (40 in parallel) across 40 students and 2 branches, with 40 intentional overpayment attempts mixed alongside 200 valid payments.
2. **Same-student contention:** 20 simultaneous payments of 600 BDT against one student with 3,000 BDT due (must accept strictly 5 and reject 15 with `422`).
3. **Concurrent reversal storm:** 10 simultaneous reversals on a single payment (must accept strictly 1 and return `409` for the other 9).
4. **Receipt sequence audit:** Reads both branches' daily collections and verifies every receipt is 10 digits, starts with the branch code, and runs sequentially from `0000001` with zero gaps and zero duplicates.

### Measured Results

Tested locally on Windows 11 (single .NET 8 instance, local PostgreSQL 19):

| Scenario | Result |
|---|---|
| 240 concurrent payments (concurrency = 40, 2 branches) | Completed in **1.06s** (**227.0 req/s**), `201 = 200`, `422 = 40`, `other = 0` |
| Burst request latency | `p50 = 46.0 ms`, `p95 = 875.9 ms`, `p99 = 1018.1 ms`, `max = 1051.2 ms` |
| Same-student storm (20 × 600 BDT vs 3,000 due) | `201 = 5`, `422 = 15`, final due = `0` |
| Concurrent reversal storm (10 simultaneous reversals) | `201 = 1`, `409 = 9` |
| Receipt continuity audit — Branch `001` | 107 receipts (`0010000001`–`0010000107`), unique = true, gap-free = true |
| Receipt continuity audit — Branch `002` | 98 receipts (`0020000001`–`0020000098`), unique = true, gap-free = true |

All invariants passed with zero receipt gaps, zero duplicates, and zero overpayments.
