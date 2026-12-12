import { useCallback, useEffect, useState } from 'react';
import { api } from '../api/client';
import Alert from '../components/Alert';
import { formatBdDateTime, formatTaka, getTodayBdDate } from '../utils/time';

export default function DailyCollectionPage({ branches, activeBranchId, onSelectStudent }) {
  const [branchId, setBranchId] = useState(activeBranchId ? String(activeBranchId) : '');
  const [date, setDate] = useState(() => getTodayBdDate());
  const [report, setReport] = useState(null);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState('');

  useEffect(() => {
    if (activeBranchId) {
      setBranchId(String(activeBranchId));
    }
  }, [activeBranchId]);

  const loadReport = useCallback(async (targetBranchId, targetDate) => {
    if (!targetBranchId) {
      setReport(null);
      return;
    }
    setLoading(true);
    setError('');
    try {
      const data = await api.getDailyCollection(targetBranchId, targetDate);
      setReport(data);
    } catch (err) {
      setError(err.message);
      setReport(null);
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => {
    if (branchId && date) {
      loadReport(branchId, date);
    }
  }, [branchId, date, loadReport]);

  function handleSubmit(e) {
    e.preventDefault();
    loadReport(branchId, date);
  }

  return (
    <div>
      <div className="page-header">
        <h1>Daily Collection Report (দৈনিক collection)</h1>
      </div>

      <div className="card">
        <form onSubmit={handleSubmit} className="form-grid" style={{ alignItems: 'end' }}>
          <div className="form-group" style={{ marginBottom: 0 }}>
            <label htmlFor="col-branch">Branch</label>
            <select
              id="col-branch"
              value={branchId}
              onChange={(e) => setBranchId(e.target.value)}
            >
              <option value="">-- Select Branch --</option>
              {branches.map((b) => (
                <option key={b.id} value={b.id}>
                  [{b.code}] {b.name}
                </option>
              ))}
            </select>
          </div>

          <div className="form-group" style={{ marginBottom: 0 }}>
            <label htmlFor="col-date">Date (Bangladesh Time, Asia/Dhaka)</label>
            <input
              id="col-date"
              type="date"
              value={date}
              onChange={(e) => setDate(e.target.value)}
              required
            />
          </div>

          <div className="row-inline">
            <button type="submit" className="btn btn-primary" disabled={loading || !branchId}>
              {loading ? 'Loading...' : 'Load Report'}
            </button>
            <button
              type="button"
              className="btn btn-secondary"
              onClick={() => setDate(getTodayBdDate())}
            >
              Today (BD)
            </button>
          </div>
        </form>
      </div>

      {branches.length === 0 && (
        <Alert type="warning" message="No branches found. Create a branch in Setup first." />
      )}

      <Alert type="error" message={error} onClose={() => setError('')} />

      {report && (
        <>
          <div className="summary-grid">
            <div className="stat-card">
              <div className="stat-label">Total Collected ({report.paymentCount})</div>
              <div className="stat-value paid">{formatTaka(report.totalCollected)}</div>
            </div>
            <div className="stat-card">
              <div className="stat-label">Total Reversed ({report.reversalCount})</div>
              <div className="stat-value due">{formatTaka(report.totalReversed)}</div>
            </div>
            <div className="stat-card">
              <div className="stat-label">Net Cash Collection</div>
              <div className="stat-value">{formatTaka(report.netCollection)}</div>
            </div>
            <div className="stat-card">
              <div className="stat-label">Report Day</div>
              <div className="stat-value" style={{ fontSize: '1.05rem' }}>
                {report.date}
                <div className="hint">{report.timeZone} (UTC+6)</div>
              </div>
            </div>
          </div>

          <div className="card">
            <h2>
              Payments Collected on {report.date} — [{report.branchCode}] {report.branchName}
            </h2>
            {report.payments.length === 0 ? (
              <div className="empty-state">No payments collected on this date.</div>
            ) : (
              <div className="table-wrap">
                <table>
                  <thead>
                    <tr>
                      <th>Receipt No.</th>
                      <th>Student</th>
                      <th>Mobile</th>
                      <th>Received At (BD Time)</th>
                      <th className="num">Amount</th>
                      <th>Same-Day Status</th>
                    </tr>
                  </thead>
                  <tbody>
                    {report.payments.map((p) => (
                      <tr key={p.paymentId}>
                        <td className="mono">{p.receiptNumber}</td>
                        <td>
                          <button
                            type="button"
                            className="btn btn-secondary btn-sm"
                            onClick={() => onSelectStudent(p.studentId)}
                          >
                            {p.studentName}
                          </button>
                        </td>
                        <td className="mono">{p.studentMobile}</td>
                        <td>{formatBdDateTime(p.receivedAt)}</td>
                        <td className="num">{formatTaka(p.amount)}</td>
                        <td>
                          {p.isReversed ? (
                            <span className="badge badge-reversed">Reversed Same Day</span>
                          ) : (
                            <span className="badge badge-active">Collected</span>
                          )}
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            )}
          </div>

          <div className="card">
            <h2>Reversals Recorded on {report.date}</h2>
            <p className="hint" style={{ marginTop: 0 }}>
              Reversals are counted on the day reversed, under the original payment&apos;s branch.
            </p>
            {report.reversals.length === 0 ? (
              <div className="empty-state">No reversals recorded on this date.</div>
            ) : (
              <div className="table-wrap">
                <table>
                  <thead>
                    <tr>
                      <th>Receipt No.</th>
                      <th>Student</th>
                      <th>Reason</th>
                      <th>Original Payment (BD)</th>
                      <th>Reversed At (BD)</th>
                      <th className="num">Amount</th>
                    </tr>
                  </thead>
                  <tbody>
                    {report.reversals.map((r) => (
                      <tr key={r.reversalId}>
                        <td className="mono">{r.receiptNumber}</td>
                        <td>
                          <button
                            type="button"
                            className="btn btn-secondary btn-sm"
                            onClick={() => onSelectStudent(r.studentId)}
                          >
                            {r.studentName}
                          </button>
                        </td>
                        <td>{r.reason}</td>
                        <td>{formatBdDateTime(r.originalReceivedAt)}</td>
                        <td>{formatBdDateTime(r.reversedAt)}</td>
                        <td className="num" style={{ color: '#c81e1e', fontWeight: 600 }}>
                          - {formatTaka(r.amount)}
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            )}
          </div>
        </>
      )}
    </div>
  );
}
