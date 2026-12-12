import { useCallback, useEffect, useState } from 'react';
import { api } from '../api/client';
import Alert from '../components/Alert';
import { formatBdDate, formatTaka } from '../utils/time';

export default function StudentsPage({ onSelectStudent, onGoEnroll }) {
  const [searchInput, setSearchInput] = useState('');
  const [students, setStudents] = useState([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState('');

  const loadStudents = useCallback(async (query) => {
    setLoading(true);
    setError('');
    try {
      const data = await api.getStudents(query);
      setStudents(data || []);
    } catch (err) {
      setError(err.message);
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => {
    const timer = setTimeout(() => {
      loadStudents(searchInput);
    }, 220);
    return () => clearTimeout(timer);
  }, [searchInput, loadStudents]);

  function handleSearchSubmit(e) {
    e.preventDefault();
    loadStudents(searchInput);
  }

  return (
    <div>
      <div className="page-header">
        <h1>Students (Student তালিকা)</h1>
        <button type="button" className="btn btn-primary" onClick={onGoEnroll}>
          + Enroll Student
        </button>
      </div>

      <div className="card">
        <form onSubmit={handleSearchSubmit} className="row-inline" style={{ marginBottom: '1rem' }}>
          <input
            type="text"
            placeholder="Search by student name or mobile..."
            value={searchInput}
            onChange={(e) => setSearchInput(e.target.value)}
            style={{
              flex: '1 1 260px',
              padding: '0.52rem 0.65rem',
              border: '1px solid #c3cdd9',
              borderRadius: '6px',
              fontSize: '0.93rem',
            }}
          />
          <button type="submit" className="btn btn-primary" disabled={loading}>
            Search
          </button>
          {searchInput && (
            <button
              type="button"
              className="btn btn-secondary"
              onClick={() => setSearchInput('')}
            >
              Clear
            </button>
          )}
        </form>

        <Alert type="error" message={error} onClose={() => setError('')} />

        {loading ? (
          <div className="empty-state">Loading students...</div>
        ) : students.length === 0 ? (
          <div className="empty-state">
            {searchInput.trim()
              ? `No students matched "${searchInput.trim()}".`
              : 'No students enrolled yet.'}
          </div>
        ) : (
          <div className="table-wrap">
            <table>
              <thead>
                <tr>
                  <th>ID</th>
                  <th>Student</th>
                  <th>Mobile</th>
                  <th>Program</th>
                  <th>Branch</th>
                  <th>Enrolled (BD)</th>
                  <th className="num">Payable</th>
                  <th className="num">Paid</th>
                  <th className="num">Due</th>
                  <th>Action</th>
                </tr>
              </thead>
              <tbody>
                {students.map((s) => (
                  <tr key={s.id}>
                    <td className="mono">#{s.id}</td>
                    <td>
                      <strong>{s.name}</strong>
                    </td>
                    <td className="mono">{s.mobile}</td>
                    <td>{s.programName}</td>
                    <td>{s.branchName}</td>
                    <td>{formatBdDate(s.enrolledAt)}</td>
                    <td className="num">{formatTaka(s.totalPayable)}</td>
                    <td className="num">{formatTaka(s.totalPaid)}</td>
                    <td className="num">
                      <span className={`badge ${s.due > 0 ? 'badge-due' : 'badge-active'}`}>
                        {formatTaka(s.due)}
                      </span>
                    </td>
                    <td>
                      <button
                        type="button"
                        className="btn btn-secondary btn-sm"
                        onClick={() => onSelectStudent(s.id)}
                      >
                        Details
                      </button>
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
