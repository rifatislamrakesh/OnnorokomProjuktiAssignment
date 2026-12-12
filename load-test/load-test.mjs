// Zero-dependency Node.js (18+) load & concurrency test for Student Fee & Due Ledger.
// Usage: node load-test/load-test.mjs
// Optional env: API_BASE_URL=http://localhost:8080

const BASE_URL = (process.env.API_BASE_URL || 'http://localhost:8080').replace(/\/+$/, '');
const RUN_TAG = Date.now().toString(36);

async function apiCall(method, path, body = undefined, headers = {}) {
  const start = performance.now();
  const res = await fetch(`${BASE_URL}${path}`, {
    method,
    headers: {
      Accept: 'application/json',
      ...(body !== undefined ? { 'Content-Type': 'application/json' } : {}),
      ...headers,
    },
    body: body !== undefined ? JSON.stringify(body) : undefined,
  });
  const elapsedMs = performance.now() - start;
  const text = await res.text();
  let json = null;
  try {
    json = text ? JSON.parse(text) : null;
  } catch {
    json = text;
  }
  return { status: res.status, data: json, elapsedMs };
}

function percentile(sorted, p) {
  if (sorted.length === 0) return 0;
  const idx = Math.min(sorted.length - 1, Math.ceil((p / 100) * sorted.length) - 1);
  return sorted[idx];
}

function getTodayBdDate() {
  return new Intl.DateTimeFormat('en-CA', {
    timeZone: 'Asia/Dhaka',
    year: 'numeric',
    month: '2-digit',
    day: '2-digit',
  }).format(new Date());
}

async function runWithConcurrency(items, concurrency, fn) {
  const results = new Array(items.length);
  let cursor = 0;

  async function worker() {
    while (true) {
      const i = cursor++;
      if (i >= items.length) break;
      results[i] = await fn(items[i], i);
    }
  }

  const workers = Array.from({ length: Math.min(concurrency, items.length) }, () => worker());
  await Promise.all(workers);
  return results;
}

async function main() {
  console.log(`Target API: ${BASE_URL}`);
  const health = await apiCall('GET', '/health');
  if (health.status !== 200) {
    throw new Error(`Backend health check failed (${health.status})`);
  }
  console.log('Health:', health.data);

  // Setup isolated branches & program for this load test run
  const branchA = await apiCall('POST', '/branches', { name: `LoadBranch-A-${RUN_TAG}` });
  const branchB = await apiCall('POST', '/branches', { name: `LoadBranch-B-${RUN_TAG}` });
  if (branchA.status !== 201 || branchB.status !== 201) {
    throw new Error('Failed to create test branches');
  }

  const program = await apiCall('POST', '/programs', {
    name: `LoadProgram-${RUN_TAG}`,
    courses: [
      { name: 'Frontend', fee: 6000 },
      { name: 'Backend', fee: 4000 },
    ],
  });
  if (program.status !== 201) {
    throw new Error('Failed to create test program');
  }

  const courseIds = program.data.courses.map((c) => c.id);
  const branchIds = [branchA.data.id, branchB.data.id];

  // Enroll 40 students (each payable = 10,000 BDT)
  const studentCount = 40;
  const studentIndices = Array.from({ length: studentCount }, (_, i) => i);
  const enrollResults = await runWithConcurrency(studentIndices, 10, async (i) => {
    const res = await apiCall('POST', '/students', {
      name: `Load Student ${RUN_TAG}-${i + 1}`,
      mobile: `017${String(10000000 + i).slice(-8)}`,
      branchId: branchIds[i % 2],
      programId: program.data.id,
      courseIds,
      discountPercent: 0,
    });
    if (res.status !== 201) {
      throw new Error(`Enrollment failed: ${res.status} ${JSON.stringify(res.data)}`);
    }
    return res.data;
  });

  // Scenario 1: High-concurrency burst across 40 students (240 requests @ 40 concurrency)
  // Each student has 10,000 due; we send 6 payments of 2,000 each -> max 5 can succeed (10,000),
  // 6th MUST fail with 422. That exercises high throughput + deliberate failures simultaneously.
  const paymentJobs = [];
  for (const s of enrollResults) {
    for (let k = 0; k < 6; k += 1) {
      paymentJobs.push({
        studentId: s.id,
        branchId: branchIds[(s.id + k) % 2],
        amount: 2000,
      });
    }
  }

  console.log(`\n[1] Running burst: ${paymentJobs.length} concurrent payments (concurrency=40)...`);
  const burstStart = performance.now();
  const burstResults = await runWithConcurrency(paymentJobs, 40, (job) =>
    apiCall('POST', `/students/${job.studentId}/payments`, {
      branchId: job.branchId,
      amount: job.amount,
    })
  );
  const burstDurationSec = (performance.now() - burstStart) / 1000;

  const burst201 = burstResults.filter((r) => r.status === 201);
  const burst422 = burstResults.filter((r) => r.status === 422);
  const burstOther = burstResults.filter((r) => r.status !== 201 && r.status !== 422);
  const latencies = burstResults.map((r) => r.elapsedMs).sort((a, b) => a - b);

  console.log(`    Completed in ${burstDurationSec.toFixed(2)}s (${(paymentJobs.length / burstDurationSec).toFixed(1)} req/s)`);
  console.log(`    Status breakdown: 201=${burst201.length} (expected 200), 422=${burst422.length} (expected 40), other=${burstOther.length}`);
  console.log(
    `    Latency (ms): p50=${percentile(latencies, 50).toFixed(1)}, p95=${percentile(latencies, 95).toFixed(1)}, p99=${percentile(latencies, 99).toFixed(1)}, max=${latencies[latencies.length - 1].toFixed(1)}`
  );

  // Scenario 2: Same-student hot contention (20 simultaneous payments of 600 vs 3000 due)
  const hotStudent = await apiCall('POST', '/students', {
    name: `Hot Contention ${RUN_TAG}`,
    mobile: '01899999999',
    branchId: branchA.data.id,
    programId: program.data.id,
    courseIds: [program.data.courses[1].id], // 4000 fee
    discountPercent: 25, // 3000 payable
  });

  console.log('\n[2] Running same-student storm: 20 simultaneous payments of 600 BDT against 3,000 BDT due...');
  const hotResults = await Promise.all(
    Array.from({ length: 20 }, () =>
      apiCall('POST', `/students/${hotStudent.data.id}/payments`, {
        branchId: branchA.data.id,
        amount: 600,
      })
    )
  );
  const hot201 = hotResults.filter((r) => r.status === 201);
  const hot422 = hotResults.filter((r) => r.status === 422);
  const hotAfter = await apiCall('GET', `/students/${hotStudent.data.id}`);
  console.log(`    201=${hot201.length} (expected 5), 422=${hot422.length} (expected 15), finalDue=${hotAfter.data.due} (expected 0)`);

  // Scenario 3: Double-reversal race (10 simultaneous reversals on 1 payment)
  const targetPaymentId = hot201[0].data.id;
  console.log('\n[3] Running concurrent reversal storm: 10 simultaneous reversals on 1 payment...');
  const revResults = await Promise.all(
    Array.from({ length: 10 }, (_, idx) =>
      apiCall('POST', `/payments/${targetPaymentId}/reversal`, {
        reason: `Concurrent reversal test #${idx + 1}`,
      })
    )
  );
  const rev201 = revResults.filter((r) => r.status === 201);
  const rev409 = revResults.filter((r) => r.status === 409);
  console.log(`    201=${rev201.length} (expected 1), 409=${rev409.length} (expected 9)`);

  // Scenario 4: Verify receipt sequence continuity (zero gaps, zero duplicates) per branch
  console.log('\n[4] Auditing receipt sequences across both branches...');
  const todayBd = getTodayBdDate();
  let allReceiptsValid = true;
  for (const branch of [branchA.data, branchB.data]) {
    const col = await apiCall('GET', `/branches/${branch.id}/collections?date=${todayBd}`);
    const receipts = col.data.payments.map((p) => p.receiptNumber).sort();
    const unique = new Set(receipts);
    const seqNums = receipts.map((r) => Number(r.slice(3)));
    let gapFound = false;
    for (let i = 0; i < seqNums.length; i += 1) {
      if (seqNums[i] !== i + 1) {
        gapFound = true;
        break;
      }
    }
    const prefixOk = receipts.every((r) => r.length === 10 && r.startsWith(branch.code));
    const ok = !gapFound && unique.size === receipts.length && prefixOk;
    if (!ok) allReceiptsValid = false;
    console.log(
      `    Branch [${branch.code}] ${branch.name}: count=${receipts.length}, range=${receipts[0]}..${receipts[receipts.length - 1]}, unique=${unique.size === receipts.length}, gapFree=${!gapFound}, format10Digit=${prefixOk}`
    );
  }

  const allPassed =
    burst201.length === 200 &&
    burst422.length === 40 &&
    burstOther.length === 0 &&
    hot201.length === 5 &&
    hot422.length === 15 &&
    hotAfter.data.due === 0 &&
    rev201.length === 1 &&
    rev409.length === 9 &&
    allReceiptsValid;

  console.log(`\nLOAD TEST RESULT: ${allPassed ? 'ALL INVARIANTS PASSED' : 'FAILED'}`);
  if (!allPassed) process.exit(1);
}

main().catch((err) => {
  console.error('Load test error:', err);
  process.exit(1);
});
