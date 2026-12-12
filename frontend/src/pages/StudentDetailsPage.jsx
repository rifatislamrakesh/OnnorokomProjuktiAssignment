import { useCallback, useEffect, useRef, useState } from 'react';
import { api } from '../api/client';
import Alert from '../components/Alert';
import {
  bdLocalInputToIso,
  formatBdDateTime,
  formatTaka,
  generateIdempotencyKey,
  getNowBdDateTimeLocal,
} from '../utils/time';

export default function StudentDetailsPage({ studentId, activeBranch, onBack }) {
  const [student, setStudent] = useState(null);
  const [loading, setLoading] = useState(true);
  const [loadError, setLoadError] = useState('');

  // Take Payment state + double-click protection
  const [amount, setAmount] = useState('');
  const [receivedAt, setReceivedAt] = useState('');
  const [isPaying, setIsPaying] = useState(false);
  const paymentLockRef = useRef(false);
  const paymentIdemKeyRef = useRef(generateIdempotencyKey());
  const [paymentError, setPaymentError] = useState('');
  const [lastReceipt, setLastReceipt] = useState(null);

  // Reversal state + double-click protection
  const [openReverseId, setOpenReverseId] = useState(null);
  const [reverseReason, setReverseReason] = useState('');
  const [reversingId, setReversingId] = useState(null);
  const reversalLockRef = useRef(false);
  const reversalIdemKeysRef = useRef({});
  const [reverseError, setReverseError] = useState('');
  const [reverseSuccess, setReverseSuccess] = useState('');

  const loadDetails = useCallback(async () => {
    setLoading(true);
    setLoadError('');
    try {
      const data = await api.getStudentDetails(studentId);
      setStudent(data);
    } catch (err) {
      setLoadError(err.message);
    } finally {
      setLoading(false);
    }
  }, [studentId]);

  useEffect(() => {
    loadDetails();
  }, [loadDetails]);

  function handleAmountChange(val) {
    setAmount(val);
    paymentIdemKeyRef.current = generateIdempotencyKey();
  }

  function handleReceivedAtChange(val) {
    setReceivedAt(val);
    paymentIdemKeyRef.current = generateIdempotencyKey();
  }

  async function handleTakePayment(e) {
    e.preventDefault();
    // Synchronous guard prevents rapid double-click before React disables the button.
    if (paymentLockRef.current) return;

    setPaymentError('');
    setLastReceipt(null);

    if (!activeBranch) {
      setPaymentError('Please select your cashier branch from the dropdown at the top of the page.');
      return;
    }

    const amountText = String(amount).trim();
    if (!/^\d+$/.test(amountText) || Number(amountText) <= 0) {
      setPaymentError('Payment amount must be a positive whole Taka amount.');
      return;
    }

    const payload = {
      branchId: activeBranch.id,
      amount: Number(amountText),
      receivedAt: bdLocalInputToIso(receivedAt),
    };

    paymentLockRef.current = true;
    setIsPaying(true);
    try {
      const created = await api.takePayment(studentId, payload, paymentIdemKeyRef.current);
      setLastReceipt(created);
      setAmount('');
      setReceivedAt('');
      paymentIdemKeyRef.current = generateIdempotencyKey();
      await loadDetails();
    } catch (err) {
      setPaymentError(err.message);
      // Rotate key on validation/business-rule rejection so a corrected retry gets a fresh key.
      if (err.status >= 400 && err.status < 500) {
        paymentIdemKeyRef.current = generateIdempotencyKey();
      }
    } finally {
      paymentLockRef.current = false;
      setIsPaying(false);
    }
  }

  function openReverseForm(paymentId) {
    setReverseError('');
    setReverseSuccess('');
    setOpenReverseId(paymentId);
    setReverseReason('');
    reversalIdemKeysRef.current[paymentId] = generateIdempotencyKey();
  }

  function cancelReverseForm() {
    setOpenReverseId(null);
    setReverseReason('');
    setReverseError('');
  }

  async function handleConfirmReverse(paymentId) {
    if (reversalLockRef.current) return;

    setReverseError('');
    setReverseSuccess('');

    const reason = reverseReason.trim();
    if (!reason) {
      setReverseError('Please enter a reason for reversing this payment.');
      return;
    }

    if (!reversalIdemKeysRef.current[paymentId]) {
      reversalIdemKeysRef.current[paymentId] = generateIdempotencyKey();
    }

    reversalLockRef.current = true;
    setReversingId(paymentId);
    try {
      const rev = await api.reversePayment(
        paymentId,
        reason,
        reversalIdemKeysRef.current[paymentId]
      );
      delete reversalIdemKeysRef.current[paymentId];
      setOpenReverseId(null);
      setReverseReason('');
      setReverseSuccess(
        `Payment receipt ${rev.receiptNumber} (${formatTaka(rev.amount)}) has been reversed under ${rev.branchName}.`
      );
      await loadDetails();
    } catch (err) {
      setReverseError(err.message);
      if (err.status >= 400 && err.status < 500) {
        reversalIdemKeysRef.current[paymentId] = generateIdempotencyKey();
      }
    } finally {
      reversalLockRef.current = false;
      setReversingId(null);
    }
  }

  if (loading && !student) {
    return (
      <div className="card">
        <div className="empty-state">Loading student account...</div>
      </div>
    );
  }

  if (loadError && !student) {
    return (
      <div>
        <button type="button" className="btn btn-secondary" onClick={onBack} style={{ marginBottom: '1rem' }}>
          ← Back to Students
        </button>
        <Alert type="error" message={loadError} />
        <button type="button" className="btn btn-primary" onClick={loadDetails}>
          Retry
        </button>
      </div>
    );
  }

  if (!student) return null;

  return (
    <div>
      <div className="page-header">
        <div className="row-inline">
          <button type="button" className="btn btn-secondary btn-sm" onClick={onBack}>
            ← Back
          </button>
          <h1>
            {student.name} <span className="mono" style={{ fontSize: '0.95rem', color: '#5a6778' }}>#{student.id}</span>
          </h1>
        </div>
        <button type="button" className="btn btn-secondary btn-sm" onClick={loadDetails} disabled={loading}>
          {loading ? 'Refreshing...' : 'Refresh'}
        </button>
      </div>

      <Alert type="error" message={loadError} onClose={() => setLoadError('')} />

      <div className="card" style={{ marginBottom: '1rem' }}>
        <div className="row-inline" style={{ justifyContent: 'space-between' }}>
          <div>
            <strong>Mobile:</strong> <span className="mono">{student.mobile}</span> &nbsp;|&nbsp;{' '}
            <strong>Program:</strong> {student.programName} &nbsp;|&nbsp;{' '}
            <strong>Enrollment Branch:</strong> {student.branchName}
          </div>
          <div className="hint">Enrolled: {formatBdDateTime(student.enrolledAt)} (BD Time)</div>
        </div>
      </div>

      <div className="summary-grid">
        <div className="stat-card">
          <div className="stat-label">Total Course Fee</div>
          <div className="stat-value">{formatTaka(student.totalFee)}</div>
        </div>
        <div className="stat-card">
          <div className="stat-label">Discount ({student.discountPercent}%)</div>
          <div className="stat-value">{formatTaka(student.discountAmount)}</div>
        </div>
        <div className="stat-card">
          <div className="stat-label">Total Payable</div>
          <div className="stat-value">{formatTaka(student.totalPayable)}</div>
        </div>
        <div className="stat-card">
          <div className="stat-label">Total Paid</div>
          <div className="stat-value paid">{formatTaka(student.totalPaid)}</div>
        </div>
        <div className="stat-card">
          <div className="stat-label">Remaining Due</div>
          <div className={`stat-value ${student.due > 0 ? 'due' : 'paid'}`}>
            {formatTaka(student.due)}
          </div>
        </div>
      </div>

      <div className="grid-2">
        <div className="card">
          <h2>Enrolled Courses (Fee Snapshot)</h2>
          <div className="table-wrap">
            <table>
              <thead>
                <tr>
                  <th>Course</th>
                  <th className="num">Fee at Enrollment</th>
                </tr>
              </thead>
              <tbody>
                {student.courses.map((c) => (
                  <tr key={c.courseId}>
                    <td>{c.courseName}</td>
                    <td className="num">{formatTaka(c.fee)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>

        <div className="card">
          <h2>Take Payment (টাকা নাও)</h2>

          {lastReceipt && (
            <div className="receipt-banner">
              <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center' }}>
                <strong style={{ color: '#065f46' }}>Payment Recorded — Receipt Issued</strong>
                <button
                  type="button"
                  className="alert-close"
                  onClick={() => setLastReceipt(null)}
                  aria-label="Close receipt banner"
                >
                  ×
                </button>
              </div>
              <div style={{ marginTop: '0.35rem', fontSize: '0.93rem' }}>
                Receipt No:{' '}
                <strong className="mono" style={{ fontSize: '1.05rem' }}>
                  {lastReceipt.receiptNumber}
                </strong>
                <br />
                Amount: <strong>{formatTaka(lastReceipt.amount)}</strong> &nbsp;|&nbsp; Branch:{' '}
                <strong>{lastReceipt.branchName}</strong>
                <br />
                Received At: {formatBdDateTime(lastReceipt.receivedAt)} (BD Time)
              </div>
            </div>
          )}

          <Alert type="error" message={paymentError} onClose={() => setPaymentError('')} />

          {!activeBranch ? (
            <Alert
              type="warning"
              message="No cashier branch selected. Choose your branch in the top bar (or create one in Setup)."
            />
          ) : (
            <div className="hint" style={{ marginBottom: '0.75rem' }}>
              Payment will be recorded under:{' '}
              <strong>
                [{activeBranch.code}] {activeBranch.name}
              </strong>
            </div>
          )}

          {student.due <= 0 ? (
            <Alert type="info" message="This student has no remaining due (0 BDT)." />
          ) : (
            <form onSubmit={handleTakePayment}>
              <div className="form-group">
                <label htmlFor="pay-amount">Amount (Whole Taka) *</label>
                <div className="row-inline">
                  <input
                    id="pay-amount"
                    type="number"
                    min={1}
                    step={1}
                    placeholder={`Max ${student.due}`}
                    value={amount}
                    onChange={(e) => handleAmountChange(e.target.value)}
                    style={{ flex: 1 }}
                    required
                  />
                  <button
                    type="button"
                    className="btn btn-secondary btn-sm"
                    onClick={() => handleAmountChange(String(student.due))}
                  >
                    Fill Due ({student.due})
                  </button>
                </div>
              </div>

              <div className="form-group">
                <label htmlFor="pay-received-at">
                  Payment Time (Optional — Bangladesh Time, UTC+6)
                </label>
                <input
                  id="pay-received-at"
                  type="datetime-local"
                  max={getNowBdDateTimeLocal()}
                  value={receivedAt}
                  onChange={(e) => handleReceivedAtChange(e.target.value)}
                />
                <span className="hint">
                  Leave empty to use current time. Cannot be in the future.
                </span>
              </div>

              <button
                type="submit"
                className="btn btn-primary"
                disabled={isPaying || !activeBranch}
              >
                {isPaying ? 'Processing Payment...' : 'Take Payment'}
              </button>
            </form>
          )}
        </div>
      </div>

      <div className="card">
        <h2>Payments &amp; Reversals ({student.payments.length})</h2>
        <p className="hint" style={{ marginTop: 0 }}>
          All timestamps are displayed in Bangladesh Time (Asia/Dhaka, UTC+6). Payments cannot be deleted or edited; reverse mistakes with a reason.
        </p>

        <Alert type="error" message={reverseError} onClose={() => setReverseError('')} />
        <Alert type="success" message={reverseSuccess} onClose={() => setReverseSuccess('')} />

        {student.payments.length === 0 ? (
          <div className="empty-state">No payments recorded for this student yet.</div>
        ) : (
          <div className="table-wrap">
            <table>
              <thead>
                <tr>
                  <th>Receipt No.</th>
                  <th className="num">Amount</th>
                  <th>Branch</th>
                  <th>Received At (BD Time)</th>
                  <th>Status / Reversal Details</th>
                  <th>Action</th>
                </tr>
              </thead>
              <tbody>
                {student.payments.map((p) => (
                  <tr key={p.id}>
                    <td className="mono">
                      <strong>{p.receiptNumber}</strong>
                    </td>
                    <td className="num">{formatTaka(p.amount)}</td>
                    <td>{p.branchName}</td>
                    <td>{formatBdDateTime(p.receivedAt)}</td>
                    <td>
                      {p.isReversed && p.reversal ? (
                        <div>
                          <span className="badge badge-reversed">Reversed</span>
                          <div className="hint" style={{ marginTop: '0.25rem' }}>
                            <strong>Reason:</strong> {p.reversal.reason}
                            <br />
                            <strong>Reversed At:</strong> {formatBdDateTime(p.reversal.reversedAt)}
                            <br />
                            <strong>Attributed Branch:</strong> {p.reversal.branchName}
                          </div>
                        </div>
                      ) : (
                        <span className="badge badge-active">Active</span>
                      )}
                    </td>
                    <td>
                      {p.isReversed ? (
                        <span className="hint">—</span>
                      ) : openReverseId === p.id ? (
                        <div className="reversal-inline-form">
                          <div className="form-group" style={{ marginBottom: '0.5rem' }}>
                            <label htmlFor={`rev-reason-${p.id}`}>Reversal Reason *</label>
                            <textarea
                              id={`rev-reason-${p.id}`}
                              rows={2}
                              placeholder="e.g. Wrong student / wrong amount"
                              value={reverseReason}
                              onChange={(e) => {
                                setReverseReason(e.target.value);
                                reversalIdemKeysRef.current[p.id] = generateIdempotencyKey();
                              }}
                            />
                          </div>
                          <div className="row-inline">
                            <button
                              type="button"
                              className="btn btn-danger btn-sm"
                              disabled={reversingId === p.id}
                              onClick={() => handleConfirmReverse(p.id)}
                            >
                              {reversingId === p.id ? 'Reversing...' : 'Confirm Reverse'}
                            </button>
                            <button
                              type="button"
                              className="btn btn-secondary btn-sm"
                              disabled={reversingId === p.id}
                              onClick={cancelReverseForm}
                            >
                              Cancel
                            </button>
                          </div>
                        </div>
                      ) : (
                        <button
                          type="button"
                          className="btn btn-danger btn-sm"
                          onClick={() => openReverseForm(p.id)}
                        >
                          Reverse
                        </button>
                      )}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </div>
    </div>
  );
}
