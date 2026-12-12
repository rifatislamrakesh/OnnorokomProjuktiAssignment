import { useCallback, useEffect, useState } from 'react';
import { api } from '../api/client';
import Alert from '../components/Alert';
import { formatTaka } from '../utils/time';

export default function BranchDueReportPage({ branches, activeBranchId }) {
  const [branchId, setBranchId] = useState(activeBranchId ? String(activeBranchId) : '');
  const [report, setReport] = useState(null);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState('');

  useEffect(() => {
    if (activeBranchId) {
      setBranchId(String(activeBranchId));
    }
  }, [activeBranchId]);

  const loadReport = useCallback(async (targetBranchId) => {
    if (!targetBranchId) {
      setReport(null);
      return;
    }
    setLoading(true);
    setError('');
    try {
      const data = await api.getBranchDueReport(targetBranchId);
      setReport(data);
    } catch (err) {
      setError(err.message);
      setReport(null);
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => {
    if (branchId) {
      loadReport(branchId);
    }
  }, [branchId, loadReport]);

  return (
    <div>
      <div className="page-header">
        <h1>Branch Due Report (By Program)</h1>
      </div>

      <div className="card">
        <div className="row-inline">
          <div className="form-group" style={{ marginBottom: 0, minWidth: '260px' }}>
            <label htmlFor="due-branch">Enrollment Branch</label>
            <select
              id="due-branch"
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
          <button
            type="button"
            className="btn btn-primary"
            style={{ alignSelf: 'end' }}
            disabled={loading || !branchId}
            onClick={() => loadReport(branchId)}
          >
            {loading ? 'Refreshing...' : 'Refresh'}
          </button>
        </div>
      </div>

      {branches.length === 0 && (
        <Alert type="warning" message="No branches found. Create a branch in Setup first." />
      )}

      <Alert type="error" message={error} onClose={() => setError('')} />

      {report && (
        <>
          <div className="summary-grid">
            <div className="stat-card">
              <div className="stat-label">Enrolled Students</div>
              <div className="stat-value">{report.totalStudents}</div>
            </div>
            <div className="stat-card">
              <div className="stat-label">Total Payable</div>
              <div className="stat-value">{formatTaka(report.totalPayable)}</div>
            </div>
            <div className="stat-card">
              <div className="stat-label">Total Paid</div>
              <div className="stat-value paid">{formatTaka(report.totalPaid)}</div>
            </div>
            <div className="stat-card">
              <div className="stat-label">Total Branch Due</div>
              <div className={`stat-value ${report.totalDue > 0 ? 'due' : 'paid'}`}>
                {formatTaka(report.totalDue)}
              </div>
            </div>
          </div>

          <div className="card">
            <h2>
              Due Breakdown by Program — [{report.branchCode}] {report.branchName}
            </h2>
            {report.programs.length === 0 ? (
              <div className="empty-state">No students enrolled in this branch yet.</div>
            ) : (
              <div className="table-wrap">
                <table>
                  <thead>
                    <tr>
                      <th>Program</th>
                      <th className="num">Students</th>
                      <th className="num">Total Payable</th>
                      <th className="num">Total Paid</th>
                      <th className="num">Total Due</th>
                    </tr>
                  </thead>
                  <tbody>
                    {report.programs.map((p) => (
                      <tr key={p.programId}>
                        <td>
                          <strong>{p.programName}</strong>
                        </td>
                        <td className="num">{p.studentCount}</td>
                        <td className="num">{formatTaka(p.totalPayable)}</td>
                        <td className="num">{formatTaka(p.totalPaid)}</td>
                        <td className="num">
                          <span className={`badge ${p.totalDue > 0 ? 'badge-due' : 'badge-active'}`}>
                            {formatTaka(p.totalDue)}
                          </span>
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
