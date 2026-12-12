import { useState } from 'react';
import { api } from '../api/client';
import Alert from '../components/Alert';
import { formatBdDateTime, formatTaka } from '../utils/time';

export default function SetupPage({ branches, programs, onBranchesChanged, onProgramsChanged }) {
  // Create branch form state
  const [branchName, setBranchName] = useState('');
  const [branchCode, setBranchCode] = useState('');
  const [branchBusy, setBranchBusy] = useState(false);
  const [branchError, setBranchError] = useState('');
  const [branchSuccess, setBranchSuccess] = useState('');

  // Create program form state
  const [programName, setProgramName] = useState('');
  const [courseRows, setCourseRows] = useState([{ name: '', fee: '' }]);
  const [programBusy, setProgramBusy] = useState(false);
  const [programError, setProgramError] = useState('');
  const [programSuccess, setProgramSuccess] = useState('');

  // Inline course fee edit state
  const [editingCourseId, setEditingCourseId] = useState(null);
  const [editingFee, setEditingFee] = useState('');
  const [feeBusy, setFeeBusy] = useState(false);
  const [feeError, setFeeError] = useState('');
  const [feeSuccess, setFeeSuccess] = useState('');

  async function handleCreateBranch(e) {
    e.preventDefault();
    setBranchError('');
    setBranchSuccess('');

    const trimmedName = branchName.trim();
    const trimmedCode = branchCode.trim();
    if (!trimmedName) {
      setBranchError('Please enter a branch name.');
      return;
    }

    setBranchBusy(true);
    try {
      const created = await api.createBranch({
        name: trimmedName,
        code: trimmedCode || null,
      });
      setBranchName('');
      setBranchCode('');
      setBranchSuccess(`Branch "${created.name}" created with code ${created.code}.`);
      await onBranchesChanged(created.id);
    } catch (err) {
      setBranchError(err.message);
    } finally {
      setBranchBusy(false);
    }
  }

  function addCourseRow() {
    setCourseRows((rows) => [...rows, { name: '', fee: '' }]);
  }

  function removeCourseRow(idx) {
    setCourseRows((rows) => (rows.length <= 1 ? rows : rows.filter((_, i) => i !== idx)));
  }

  function updateCourseRow(idx, field, value) {
    setCourseRows((rows) => rows.map((row, i) => (i === idx ? { ...row, [field]: value } : row)));
  }

  async function handleCreateProgram(e) {
    e.preventDefault();
    setProgramError('');
    setProgramSuccess('');

    const trimmedProgram = programName.trim();
    if (!trimmedProgram) {
      setProgramError('Please enter a program name.');
      return;
    }

    const parsedCourses = [];
    for (let i = 0; i < courseRows.length; i += 1) {
      const name = courseRows[i].name.trim();
      const feeText = String(courseRows[i].fee).trim();
      if (!name) {
        setProgramError(`Course #${i + 1}: name is required.`);
        return;
      }
      if (!/^\d+$/.test(feeText) || Number(feeText) <= 0) {
        setProgramError(`Course "${name}": fee must be a positive whole Taka amount.`);
        return;
      }
      parsedCourses.push({ name, fee: Number(feeText) });
    }

    setProgramBusy(true);
    try {
      const created = await api.createProgram({
        name: trimmedProgram,
        courses: parsedCourses,
      });
      setProgramName('');
      setCourseRows([{ name: '', fee: '' }]);
      setProgramSuccess(`Program "${created.name}" created with ${created.courses.length} course(s).`);
      await onProgramsChanged();
    } catch (err) {
      setProgramError(err.message);
    } finally {
      setProgramBusy(false);
    }
  }

  function startEditFee(course) {
    setFeeError('');
    setFeeSuccess('');
    setEditingCourseId(course.id);
    setEditingFee(String(course.fee));
  }

  function cancelEditFee() {
    setEditingCourseId(null);
    setEditingFee('');
  }

  async function saveCourseFee(course) {
    setFeeError('');
    setFeeSuccess('');
    const feeText = String(editingFee).trim();
    if (!/^\d+$/.test(feeText) || Number(feeText) <= 0) {
      setFeeError('Course fee must be a positive whole Taka amount.');
      return;
    }

    setFeeBusy(true);
    try {
      const updated = await api.updateCourseFee(course.id, Number(feeText));
      setEditingCourseId(null);
      setEditingFee('');
      setFeeSuccess(
        `Updated "${updated.name}" fee to ${formatTaka(updated.fee)}. Already-enrolled students are not affected.`
      );
      await onProgramsChanged();
    } catch (err) {
      setFeeError(err.message);
    } finally {
      setFeeBusy(false);
    }
  }

  return (
    <div>
      <div className="page-header">
        <h1>Setup (Admin)</h1>
      </div>

      <div className="grid-2">
        <div className="card">
          <h2>Create Branch</h2>
          <Alert type="error" message={branchError} onClose={() => setBranchError('')} />
          <Alert type="success" message={branchSuccess} onClose={() => setBranchSuccess('')} />

          <form onSubmit={handleCreateBranch}>
            <div className="form-group">
              <label htmlFor="branch-name">Branch Name *</label>
              <input
                id="branch-name"
                type="text"
                maxLength={150}
                placeholder="e.g. Dhaka - Farmgate"
                value={branchName}
                onChange={(e) => setBranchName(e.target.value)}
                required
              />
            </div>

            <div className="form-group">
              <label htmlFor="branch-code">Branch Code (Optional, 3 digits)</label>
              <input
                id="branch-code"
                type="text"
                maxLength={3}
                placeholder="Leave blank to auto-assign (001–999)"
                value={branchCode}
                onChange={(e) => setBranchCode(e.target.value)}
              />
              <span className="hint">Used as the 3-digit prefix for 10-digit receipt numbers.</span>
            </div>

            <button type="submit" className="btn btn-primary" disabled={branchBusy}>
              {branchBusy ? 'Creating...' : 'Create Branch'}
            </button>
          </form>
        </div>

        <div className="card">
          <h2>Create Program &amp; Courses</h2>
          <Alert type="error" message={programError} onClose={() => setProgramError('')} />
          <Alert type="success" message={programSuccess} onClose={() => setProgramSuccess('')} />

          <form onSubmit={handleCreateProgram}>
            <div className="form-group">
              <label htmlFor="program-name">Program Name *</label>
              <input
                id="program-name"
                type="text"
                maxLength={200}
                placeholder="e.g. Web Development - Spring 2027 Batch"
                value={programName}
                onChange={(e) => setProgramName(e.target.value)}
                required
              />
            </div>

            <div className="form-group">
              <label>Courses (Whole Taka Fees) *</label>
              {courseRows.map((row, idx) => (
                <div className="course-row-inputs" key={idx}>
                  <input
                    type="text"
                    maxLength={200}
                    placeholder="Course name (e.g. Frontend)"
                    value={row.name}
                    onChange={(e) => updateCourseRow(idx, 'name', e.target.value)}
                    required
                  />
                  <input
                    type="number"
                    min={1}
                    step={1}
                    placeholder="Fee (BDT)"
                    value={row.fee}
                    onChange={(e) => updateCourseRow(idx, 'fee', e.target.value)}
                    required
                  />
                  <button
                    type="button"
                    className="btn btn-secondary btn-sm"
                    onClick={() => removeCourseRow(idx)}
                    disabled={courseRows.length <= 1}
                  >
                    Remove
                  </button>
                </div>
              ))}
              <div>
                <button type="button" className="btn btn-secondary btn-sm" onClick={addCourseRow}>
                  + Add Another Course
                </button>
              </div>
            </div>

            <button type="submit" className="btn btn-primary" disabled={programBusy}>
              {programBusy ? 'Creating...' : 'Create Program'}
            </button>
          </form>
        </div>
      </div>

      <div className="card">
        <h2>Existing Branches ({branches.length})</h2>
        {branches.length === 0 ? (
          <div className="empty-state">No branches yet. Create one above to start.</div>
        ) : (
          <div className="table-wrap">
            <table>
              <thead>
                <tr>
                  <th>Code</th>
                  <th>Branch Name</th>
                  <th>Created At (BD Time)</th>
                </tr>
              </thead>
              <tbody>
                {branches.map((b) => (
                  <tr key={b.id}>
                    <td className="mono">{b.code}</td>
                    <td>{b.name}</td>
                    <td>{formatBdDateTime(b.createdAt)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </div>

      <div className="card">
        <h2>Programs &amp; Course Fees ({programs.length})</h2>
        <p className="hint" style={{ marginTop: 0 }}>
          Changing a course fee only applies to new enrollments. Existing students keep their enrolled fee snapshot.
        </p>
        <Alert type="error" message={feeError} onClose={() => setFeeError('')} />
        <Alert type="success" message={feeSuccess} onClose={() => setFeeSuccess('')} />

        {programs.length === 0 ? (
          <div className="empty-state">No programs yet. Create a program with courses above.</div>
        ) : (
          programs.map((program) => (
            <div key={program.id} style={{ marginBottom: '1rem' }}>
              <h3 style={{ marginBottom: '0.4rem' }}>{program.name}</h3>
              <div className="table-wrap">
                <table>
                  <thead>
                    <tr>
                      <th>Course</th>
                      <th className="num">Current Fee</th>
                      <th>Last Updated (BD Time)</th>
                      <th>Action</th>
                    </tr>
                  </thead>
                  <tbody>
                    {program.courses.map((course) => (
                      <tr key={course.id}>
                        <td>{course.name}</td>
                        <td className="num">
                          {editingCourseId === course.id ? (
                            <input
                              type="number"
                              min={1}
                              step={1}
                              value={editingFee}
                              onChange={(e) => setEditingFee(e.target.value)}
                              style={{ width: '120px', padding: '0.3rem 0.45rem' }}
                            />
                          ) : (
                            formatTaka(course.fee)
                          )}
                        </td>
                        <td>{formatBdDateTime(course.updatedAt)}</td>
                        <td>
                          {editingCourseId === course.id ? (
                            <div className="row-inline">
                              <button
                                type="button"
                                className="btn btn-primary btn-sm"
                                disabled={feeBusy}
                                onClick={() => saveCourseFee(course)}
                              >
                                {feeBusy ? 'Saving...' : 'Save'}
                              </button>
                              <button
                                type="button"
                                className="btn btn-secondary btn-sm"
                                disabled={feeBusy}
                                onClick={cancelEditFee}
                              >
                                Cancel
                              </button>
                            </div>
                          ) : (
                            <button
                              type="button"
                              className="btn btn-secondary btn-sm"
                              onClick={() => startEditFee(course)}
                            >
                              Change Fee
                            </button>
                          )}
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </div>
          ))
        )}
      </div>
    </div>
  );
}
