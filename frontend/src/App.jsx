import { useCallback, useEffect, useMemo, useState } from 'react';
import { api } from './api/client';
import ErrorBoundary from './components/ErrorBoundary';
import BranchDueReportPage from './pages/BranchDueReportPage';
import DailyCollectionPage from './pages/DailyCollectionPage';
import EnrollPage from './pages/EnrollPage';
import SetupPage from './pages/SetupPage';
import StudentDetailsPage from './pages/StudentDetailsPage';
import StudentsPage from './pages/StudentsPage';

const STORAGE_BRANCH_KEY = 'cashier_active_branch_id';

const TABS = [
  { id: 'students', label: 'Students' },
  { id: 'enroll', label: 'Admission (ভর্তি)' },
  { id: 'collections', label: 'Daily Collection' },
  { id: 'due-report', label: 'Branch Due Report' },
  { id: 'setup', label: 'Setup (Admin)' },
];

export default function App() {
  const [activeTab, setActiveTab] = useState('students');
  const [selectedStudentId, setSelectedStudentId] = useState(null);

  const [branches, setBranches] = useState([]);
  const [programs, setPrograms] = useState([]);
  const [activeBranchId, setActiveBranchId] = useState(() => {
    try {
      return localStorage.getItem(STORAGE_BRANCH_KEY) || '';
    } catch {
      return '';
    }
  });

  const [bootError, setBootError] = useState('');
  const [bootLoading, setBootLoading] = useState(true);

  const loadBranches = useCallback(async (preferredBranchId = null) => {
    const data = (await api.getBranches()) || [];
    setBranches(data);
    setActiveBranchId((current) => {
      if (preferredBranchId && data.some((b) => String(b.id) === String(preferredBranchId))) {
        return String(preferredBranchId);
      }
      if (current && data.some((b) => String(b.id) === String(current))) {
        return current;
      }
      return data.length > 0 ? String(data[0].id) : '';
    });
  }, []);

  const loadPrograms = useCallback(async () => {
    const data = (await api.getPrograms()) || [];
    setPrograms(data);
  }, []);

  const loadInitialData = useCallback(async () => {
    setBootLoading(true);
    setBootError('');
    try {
      await Promise.all([loadBranches(), loadPrograms()]);
    } catch (err) {
      setBootError(err.message);
    } finally {
      setBootLoading(false);
    }
  }, [loadBranches, loadPrograms]);

  useEffect(() => {
    loadInitialData();
  }, [loadInitialData]);

  useEffect(() => {
    try {
      if (activeBranchId) {
        localStorage.setItem(STORAGE_BRANCH_KEY, activeBranchId);
      }
    } catch {
      // Ignore storage failures in restricted browser modes.
    }
  }, [activeBranchId]);

  const activeBranch = useMemo(
    () => branches.find((b) => String(b.id) === String(activeBranchId)) || null,
    [branches, activeBranchId]
  );

  function handleNavigate(tabId) {
    setSelectedStudentId(null);
    setActiveTab(tabId);
  }

  function handleOpenStudent(studentId) {
    setSelectedStudentId(studentId);
    setActiveTab('students');
  }

  return (
    <ErrorBoundary>
      <header className="topbar">
        <div className="topbar-inner">
          <div className="brand">
            Student Course Management System
            <small>Student Fee &amp; Due Ledger · Bangladesh Time (Asia/Dhaka, UTC+6)</small>
          </div>

          <div className="branch-picker">
            <label htmlFor="global-branch-select">Cashier Branch:</label>
            <select
              id="global-branch-select"
              value={activeBranchId}
              onChange={(e) => setActiveBranchId(e.target.value)}
              disabled={branches.length === 0}
            >
              {branches.length === 0 ? (
                <option value="">No branches yet</option>
              ) : (
                branches.map((b) => (
                  <option key={b.id} value={b.id}>
                    [{b.code}] {b.name}
                  </option>
                ))
              )}
            </select>
          </div>
        </div>
      </header>

      <nav className="nav-bar" aria-label="Main navigation">
        <div className="nav-inner">
          {TABS.map((tab) => (
            <button
              key={tab.id}
              type="button"
              className={`nav-btn ${activeTab === tab.id ? 'active' : ''}`}
              onClick={() => handleNavigate(tab.id)}
            >
              {tab.label}
            </button>
          ))}
        </div>
      </nav>

      <main className="container">
        {bootError && (
          <div className="alert alert-error" role="alert">
            <div>
              <strong>Backend Connection Error:</strong> {bootError}
            </div>
            <button
              type="button"
              className="btn btn-secondary btn-sm"
              onClick={loadInitialData}
              disabled={bootLoading}
            >
              {bootLoading ? 'Retrying...' : 'Retry'}
            </button>
          </div>
        )}

        {selectedStudentId ? (
          <StudentDetailsPage
            studentId={selectedStudentId}
            activeBranch={activeBranch}
            onBack={() => setSelectedStudentId(null)}
          />
        ) : activeTab === 'students' ? (
          <StudentsPage
            onSelectStudent={handleOpenStudent}
            onGoEnroll={() => handleNavigate('enroll')}
          />
        ) : activeTab === 'enroll' ? (
          <EnrollPage
            branches={branches}
            programs={programs}
            activeBranchId={activeBranchId}
            onOpenStudent={handleOpenStudent}
          />
        ) : activeTab === 'collections' ? (
          <DailyCollectionPage
            branches={branches}
            activeBranchId={activeBranchId}
            onSelectStudent={handleOpenStudent}
          />
        ) : activeTab === 'due-report' ? (
          <BranchDueReportPage branches={branches} activeBranchId={activeBranchId} />
        ) : (
          <SetupPage
            branches={branches}
            programs={programs}
            onBranchesChanged={loadBranches}
            onProgramsChanged={loadPrograms}
          />
        )}
      </main>
    </ErrorBoundary>
  );
}
