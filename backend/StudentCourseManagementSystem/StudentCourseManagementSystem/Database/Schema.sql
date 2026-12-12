-- Student Course Management System - PostgreSQL Schema
-- Please run this script in a PostgreSQL database to create the necessary tables and constraints.
-- Polished by AI (Gemini)

CREATE TABLE IF NOT EXISTS branches (
    id SERIAL PRIMARY KEY,
    code VARCHAR(3) NOT NULL UNIQUE,
    name VARCHAR(150) NOT NULL UNIQUE,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    CONSTRAINT chk_branches_code_digits CHECK (code ~ '^[0-9]{3}$')
);

CREATE UNIQUE INDEX IF NOT EXISTS uq_branches_name_lower ON branches (LOWER(name));

-- RULE #1: no gaps between two consecutive receipt numbers for a branch.
-- SOLUTION: Separated receipt counter table per branch so receipt numbers are incremented
-- RULE #2: receipt numbers must be 10 digits long, padded with leading zeros.
-- SOLUTION: Use BIGINT for last_number and format it with leading zeros in the application layer.
CREATE TABLE IF NOT EXISTS branch_receipt_counters (
    branch_id INT PRIMARY KEY REFERENCES branches(id) ON DELETE RESTRICT,
    last_number BIGINT NOT NULL DEFAULT 0,
    CONSTRAINT chk_receipt_counter_range CHECK (last_number >= 0 AND last_number <= 9999999)
);

CREATE TABLE IF NOT EXISTS programs (
    id SERIAL PRIMARY KEY,
    name VARCHAR(200) NOT NULL UNIQUE,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE UNIQUE INDEX IF NOT EXISTS uq_programs_name_lower ON programs (LOWER(name));

CREATE TABLE IF NOT EXISTS courses (
    id SERIAL PRIMARY KEY,
    program_id INT NOT NULL REFERENCES programs(id) ON DELETE RESTRICT,
    name VARCHAR(200) NOT NULL,
    fee BIGINT NOT NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    CONSTRAINT chk_courses_fee_positive CHECK (fee > 0),
    CONSTRAINT uq_courses_program_name UNIQUE (program_id, name)
);

CREATE UNIQUE INDEX IF NOT EXISTS uq_courses_program_name_lower ON courses (program_id, LOWER(name));

CREATE INDEX IF NOT EXISTS idx_courses_program_id ON courses(program_id);

CREATE TABLE IF NOT EXISTS students (
    id BIGSERIAL PRIMARY KEY,
    name VARCHAR(200) NOT NULL,
    mobile VARCHAR(30) NOT NULL,
    branch_id INT NOT NULL REFERENCES branches(id) ON DELETE RESTRICT,
    program_id INT NOT NULL REFERENCES programs(id) ON DELETE RESTRICT,
    total_fee BIGINT NOT NULL,
    discount_percent NUMERIC(5, 2) NOT NULL DEFAULT 0,
    discount_amount BIGINT NOT NULL,
    total_payable BIGINT NOT NULL,
    enrolled_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    CONSTRAINT chk_students_total_fee CHECK (total_fee > 0),
    CONSTRAINT chk_students_discount_percent CHECK (discount_percent >= 0 AND discount_percent <= 100),
    CONSTRAINT chk_students_discount_amount CHECK (discount_amount >= 0 AND discount_amount <= total_fee),
    CONSTRAINT chk_students_total_payable CHECK (total_payable = total_fee - discount_amount)
);

-- Indexes for faster lookups
CREATE INDEX IF NOT EXISTS idx_students_branch_id ON students(branch_id);
CREATE INDEX IF NOT EXISTS idx_students_program_id ON students(program_id);
CREATE INDEX IF NOT EXISTS idx_students_mobile ON students(mobile);
CREATE INDEX IF NOT EXISTS idx_students_name_lower ON students(LOWER(name));

-- RULE #3: Course fee at enrollment time must be immutable. 
-- If the course fee is updated later, it should not affect already enrolled students.
-- SOLUTION: Immutable snapshot of each enrolled course's fee at admission time.
-- Updating courses.fee later will never alter already-enrolled students.
CREATE TABLE IF NOT EXISTS student_courses (
    id BIGSERIAL PRIMARY KEY,
    student_id BIGINT NOT NULL REFERENCES students(id) ON DELETE RESTRICT,
    course_id INT NOT NULL REFERENCES courses(id) ON DELETE RESTRICT,
    course_name VARCHAR(200) NOT NULL,
    fee_at_enrollment BIGINT NOT NULL,
    CONSTRAINT chk_student_courses_fee_positive CHECK (fee_at_enrollment > 0),
    CONSTRAINT uq_student_courses UNIQUE (student_id, course_id)
);

-- Indexes for faster lookups
CREATE INDEX IF NOT EXISTS idx_student_courses_student_id ON student_courses(student_id);

-- Immutable payment ledger. Rows are never updated or deleted.
CREATE TABLE IF NOT EXISTS payments (
    id BIGSERIAL PRIMARY KEY,
    student_id BIGINT NOT NULL REFERENCES students(id) ON DELETE RESTRICT,
    branch_id INT NOT NULL REFERENCES branches(id) ON DELETE RESTRICT,
    receipt_number VARCHAR(10) NOT NULL UNIQUE,
    amount BIGINT NOT NULL,
    received_at TIMESTAMPTZ NOT NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    idempotency_key VARCHAR(100) UNIQUE,
    CONSTRAINT chk_payments_amount_positive CHECK (amount > 0),
    CONSTRAINT chk_payments_receipt_digits CHECK (receipt_number ~ '^[0-9]{10}$')
);

-- Indexes for faster lookups
CREATE INDEX IF NOT EXISTS idx_payments_student_id ON payments(student_id);
CREATE INDEX IF NOT EXISTS idx_payments_branch_received_at ON payments(branch_id, received_at);

-- Separate reversal ledger. UNIQUE(payment_id) enforces single reversal per payment.
-- branch_id stores the original payment's branch so daily reports attribute reversals there.
CREATE TABLE IF NOT EXISTS payment_reversals (
    id BIGSERIAL PRIMARY KEY,
    payment_id BIGINT NOT NULL UNIQUE REFERENCES payments(id) ON DELETE RESTRICT,
    branch_id INT NOT NULL REFERENCES branches(id) ON DELETE RESTRICT,
    amount BIGINT NOT NULL,
    reason TEXT NOT NULL,
    reversed_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    idempotency_key VARCHAR(100) UNIQUE,
    CONSTRAINT chk_reversals_amount_positive CHECK (amount > 0),
    CONSTRAINT chk_reversals_reason_not_blank CHECK (LENGTH(TRIM(reason)) > 0)
);

CREATE INDEX IF NOT EXISTS idx_reversals_branch_reversed_at ON payment_reversals(branch_id, reversed_at);
