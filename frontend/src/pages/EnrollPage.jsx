import { useEffect, useMemo, useRef, useState } from 'react';
import { api } from '../api/client';
import Alert from '../components/Alert';
import { calculateDiscountPreview, formatBdDateTime, formatTaka } from '../utils/time';

export default function EnrollPage({ branches, programs, activeBranchId, onOpenStudent }) {
  const [name, setName] = useState('');
  const [mobile, setMobile] = useState('');
  const [branchId, setBranchId] = useState(activeBranchId ? String(activeBranchId) : '');
  const [programId, setProgramId] = useState('');
  const [selectedCourseIds, setSelectedCourseIds] = useState([]);
  const [discountPercent, setDiscountPercent] = useState('0');

  const [submitting, setSubmitting] = useState(false);
  const submitLockRef = useRef(false);
  const [error, setError] = useState('');
  const [enrolledResult, setEnrolledResult] = useState(null);

  useEffect(() => {
    if (activeBranchId) {
      setBranchId(String(activeBranchId));
    }
  }, [activeBranchId]);

  const selectedProgram = useMemo(
    () => programs.find((p) => String(p.id) === String(programId)) || null,
    [programs, programId]
  );

  function handleProgramChange(nextId) {
    setProgramId(nextId);
    setSelectedCourseIds([]);
  }

  function toggleCourse(courseId) {
    setSelectedCourseIds((prev) =>
      prev.includes(courseId) ? prev.filter((id) => id !== courseId) : [...prev, courseId]
    );
  }

  const selectedCourses = useMemo(() => {
    if (!selectedProgram) return [];
    return selectedProgram.courses.filter((c) => selectedCourseIds.includes(c.id));
  }, [selectedProgram, selectedCourseIds]);

  const totalFeePreview = selectedCourses.reduce((sum, c) => sum + Number(c.fee), 0);
  const discountNum = discountPercent === '' ? 0 : Number(discountPercent);
  const { discountAmount: discountPreview, totalPayable: payablePreview } = calculateDiscountPreview(
    totalFeePreview,
    discountNum
  );

  async function handleSubmit(e) {
    e.preventDefault();
    if (submitLockRef.current) return;

    setError('');
    setEnrolledResult(null);

    const trimmedName = name.trim();
    const trimmedMobile = mobile.trim();
    if (!trimmedName) {
      setError('Student name is required.');
      return;
    }
    if (!trimmedMobile) {
      setError('Student mobile number is required.');
      return;
    }
    if (!branchId) {
      setError('Please select a branch (or create one in Setup first).');
      return;
    }
    if (!programId) {
      setError('Please select a program.');
      return;
    }
    if (selectedCourseIds.length === 0) {
      setError('Please select at least one course.');
      return;
    }

    const discStr = discountPercent.trim() === '' ? '0' : discountPercent.trim();
    if (!/^\d+(\.\d{1,2})?$/.test(discStr) || Number(discStr) < 0 || Number(discStr) > 100) {
      setError('Discount percent must be between 0 and 100 with at most 2 decimal places.');
      return;
    }

    submitLockRef.current = true;
    setSubmitting(true);
    try {
      const created = await api.enrollStudent({
        name: trimmedName,
        mobile: trimmedMobile,
        branchId: Number(branchId),
        programId: Number(programId),
        courseIds: selectedCourseIds,
        discountPercent: Number(discStr),
      });

      setEnrolledResult(created);
      setName('');
      setMobile('');
      setSelectedCourseIds([]);
      setDiscountPercent('0');
    } catch (err) {
      setError(err.message);
    } finally {
      submitLockRef.current = false;
      setSubmitting(false);
    }
  }

  return (
    <div>
      <div className="page-header">
        <h1>Student Admission (ভর্তি)</h1>
      </div>

      {branches.length === 0 || programs.length === 0 ? (
        <Alert
          type="warning"
          message="Create at least one branch and one program with courses in the Setup tab before enrolling a student."
        />
      ) : null}

      <div className="card">
        <h2>Enrollment Form</h2>
        <Alert type="error" message={error} onClose={() => setError('')} />

        <form onSubmit={handleSubmit}>
          <div className="form-grid">
            <div className="form-group">
              <label htmlFor="student-name">Student Name *</label>
              <input
                id="student-name"
                type="text"
                maxLength={200}
                placeholder="Full name"
                value={name}
                onChange={(e) => setName(e.target.value)}
                required
              />
            </div>

            <div className="form-group">
              <label htmlFor="student-mobile">Mobile Number *</label>
              <input
                id="student-mobile"
                type="text"
                maxLength={30}
                placeholder="e.g. 01711000000"
                value={mobile}
                onChange={(e) => setMobile(e.target.value)}
                required
              />
            </div>

            <div className="form-group">
              <label htmlFor="enroll-branch">Enrollment Branch *</label>
              <select
                id="enroll-branch"
                value={branchId}
                onChange={(e) => setBranchId(e.target.value)}
                required
              >
                <option value="">-- Select Branch --</option>
                {branches.map((b) => (
                  <option key={b.id} value={b.id}>
                    [{b.code}] {b.name}
                  </option>
                ))}
              </select>
            </div>

            <div className="form-group">
              <label htmlFor="enroll-program">Program *</label>
              <select
                id="enroll-program"
                value={programId}
                onChange={(e) => handleProgramChange(e.target.value)}
                required
              >
                <option value="">-- Select Program --</option>
                {programs.map((p) => (
                  <option key={p.id} value={p.id}>
                    {p.name}
                  </option>
                ))}
              </select>
            </div>
          </div>

          {selectedProgram && (
            <div className="form-group">
              <label>Select Courses *</label>
              <div className="course-check-list">
                {selectedProgram.courses.map((course) => (
                  <div className="course-check-item" key={course.id}>
                    <label>
                      <input
                        type="checkbox"
                        checked={selectedCourseIds.includes(course.id)}
                        onChange={() => toggleCourse(course.id)}
                      />
                      <span>{course.name}</span>
                    </label>
                    <strong className="num">{formatTaka(course.fee)}</strong>
                  </div>
                ))}
              </div>
            </div>
          )}

          <div className="form-group" style={{ maxWidth: '260px' }}>
            <label htmlFor="discount-percent">Discount % (0 to 100, max 2 decimals)</label>
            <input
              id="discount-percent"
              type="number"
              min={0}
              max={100}
              step="0.01"
              value={discountPercent}
              onChange={(e) => setDiscountPercent(e.target.value)}
            />
          </div>

          {selectedCourses.length > 0 && (
            <div className="preview-box">
              <div className="preview-row">
                <span>Selected Courses Total Fee</span>
                <span>{formatTaka(totalFeePreview)}</span>
              </div>
              <div className="preview-row">
                <span>Discount ({Number.isNaN(discountNum) ? 0 : discountNum}%, .5 rounds up)</span>
                <span>- {formatTaka(discountPreview)}</span>
              </div>
              <div className="preview-row total">
                <span>Estimated Total Payable</span>
                <span>{formatTaka(payablePreview)}</span>
              </div>
            </div>
          )}

          <button
            type="submit"
            className="btn btn-primary"
            disabled={submitting || branches.length === 0 || programs.length === 0}
          >
            {submitting ? 'Enrolling...' : 'Save Enrollment'}
          </button>
        </form>
      </div>

      {enrolledResult && (
        <div className="card" style={{ borderColor: '#34d399' }}>
          <div className="page-header" style={{ marginBottom: '0.6rem' }}>
            <h2 style={{ color: '#065f46' }}>Enrollment Saved</h2>
            <button
              type="button"
              className="btn btn-primary btn-sm"
              onClick={() => onOpenStudent(enrolledResult.id)}
            >
              Open Student Details &amp; Take Payment →
            </button>
          </div>

          <p style={{ marginTop: 0 }}>
            <strong>{enrolledResult.name}</strong> ({enrolledResult.mobile}) enrolled in{' '}
            <strong>{enrolledResult.programName}</strong> at{' '}
            <strong>{enrolledResult.branchName}</strong> on{' '}
            {formatBdDateTime(enrolledResult.enrolledAt)} (BD Time).
          </p>

          <div className="table-wrap">
            <table>
              <thead>
                <tr>
                  <th>Course</th>
                  <th className="num">Course Fee</th>
                </tr>
              </thead>
              <tbody>
                {enrolledResult.courses.map((c) => (
                  <tr key={c.courseId}>
                    <td>{c.courseName}</td>
                    <td className="num">{formatTaka(c.fee)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>

          <div className="preview-box" style={{ marginBottom: 0 }}>
            <div className="preview-row">
              <span>Total Course Fee</span>
              <span>{formatTaka(enrolledResult.totalFee)}</span>
            </div>
            <div className="preview-row">
              <span>Discount ({enrolledResult.discountPercent}%)</span>
              <span>- {formatTaka(enrolledResult.discountAmount)}</span>
            </div>
            <div className="preview-row total">
              <span>Total Payable</span>
              <span>{formatTaka(enrolledResult.totalPayable)}</span>
            </div>
          </div>
        </div>
      )}
    </div>
  );
}
