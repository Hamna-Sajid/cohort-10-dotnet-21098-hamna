import { Link } from 'react-router'
import { useDashboard, useTasks } from '../api/hooks'
import type { DashboardSummary, Task } from '../api/types'
import { useAuth } from '../auth/useAuth'
import { LedgerRow } from '../components/LedgerRow'
import { EmptyState, ErrorNotice, Loading } from '../components/States'
import { firstName, greeting, pluralize } from '../lib/format'
import { useDocumentTitle } from '../lib/useDocumentTitle'

const UP_NEXT = 6

/** Open tasks ordered by due date (no date last), across both open statuses. */
function mergeUpNext(...lists: (Task[] | undefined)[]): Task[] {
  return lists
    .flatMap((list) => list ?? [])
    .sort((a, b) => {
      if (!a.dueDate) return b.dueDate ? 1 : 0
      if (!b.dueDate) return -1
      return Date.parse(a.dueDate) - Date.parse(b.dueDate)
    })
    .slice(0, UP_NEXT)
}

export function DashboardPage() {
  useDocumentTitle('Overview')
  const { user, isAdmin } = useAuth()
  const summary = useDashboard()
  const pending = useTasks({ status: 'Pending', sortBy: 'DueDate', sortDescending: false, pageSize: UP_NEXT })
  const inProgress = useTasks({ status: 'InProgress', sortBy: 'DueDate', sortDescending: false, pageSize: UP_NEXT })
  const finished = useTasks({ status: 'Completed', sortBy: 'UpdatedAt', sortDescending: true, pageSize: 4 })

  const upNext = mergeUpNext(inProgress.data?.items, pending.data?.items)

  return (
    <div className="page">
      <header className="page-head">
        <div>
          <span className="eyebrow">{isAdmin ? 'Overview · all tasks' : 'Overview · your tasks'}</span>
          <h1 className="display">
            {greeting()}, <em>{firstName(user?.fullName ?? '')}</em>.
          </h1>
        </div>
        <Link to="/tasks/new" className="btn btn--primary">
          + New entry
        </Link>
      </header>

      {summary.isPending && <Loading label="Counting" />}
      {summary.isError && <ErrorNotice error={summary.error} />}
      {summary.data && <Tally summary={summary.data} />}

      <div className="dash-columns">
        <section aria-labelledby="up-next">
          <div className="section-head">
            <h2 id="up-next">Up next</h2>
            <Link to="/tasks?sortBy=DueDate&sortDescending=false" className="link">
              All tasks
            </Link>
          </div>
          <UpNextList
            loading={(pending.isPending && !pending.isError) || (inProgress.isPending && !inProgress.isError)}
            error={pending.error ?? inProgress.error}
            tasks={upNext}
            showAssignee={isAdmin}
          />
        </section>

        <section aria-labelledby="finished">
          <div className="section-head">
            <h2 id="finished">Recently struck through</h2>
          </div>
          <FinishedList
            loading={finished.isPending && !finished.isError}
            error={finished.error}
            tasks={finished.data?.items ?? []}
            showAssignee={isAdmin}
          />
        </section>
      </div>
    </div>
  )
}

type TaskListProps = Readonly<{ loading: boolean; error: unknown; tasks: Task[]; showAssignee: boolean }>

function UpNextList({ loading, error, tasks, showAssignee }: TaskListProps) {
  if (loading) return <Loading />
  // A failed request is reported before any empty state, so "nothing waiting" is never a guess.
  if (error && tasks.length === 0) return <ErrorNotice error={error} />
  if (tasks.length === 0) {
    return (
      <EmptyState
        title="A clear page."
        action={
          <Link to="/tasks/new" className="btn">
            Write the first entry
          </Link>
        }
      >
        Nothing is waiting on you right now.
      </EmptyState>
    )
  }
  return (
    <>
      {/* One of the two open-status requests failed: say the list may be missing tasks. */}
      {error !== null && error !== undefined && (
        <ErrorNotice error={error}> Some tasks may be missing from this list.</ErrorNotice>
      )}
      <ul className="ledger">
        {tasks.map((task) => (
          <LedgerRow key={task.id} task={task} showAssignee={showAssignee} />
        ))}
      </ul>
    </>
  )
}

function FinishedList({ loading, error, tasks, showAssignee }: TaskListProps) {
  if (loading) return <Loading />
  if (error) return <ErrorNotice error={error} />
  if (tasks.length === 0) return <p className="muted dash-aside">Completed tasks will collect here.</p>
  return (
    <ul className="ledger ledger--done">
      {tasks.map((task) => (
        <LedgerRow key={task.id} task={task} showAssignee={showAssignee} />
      ))}
    </ul>
  )
}

function Tally({ summary }: Readonly<{ summary: DashboardSummary }>) {
  const { total } = summary
  const share = (count: number) => (total === 0 ? 0 : Math.round((count / total) * 100))
  const columns = [
    { key: 'Pending', label: 'Pending', count: summary.pending },
    { key: 'InProgress', label: 'In progress', count: summary.inProgress },
    { key: 'Completed', label: 'Completed', count: summary.completed },
  ] as const

  return (
    <section className="tally" aria-label="Task counts">
      <div className="tally__grid">
        {columns.map((column) => (
          <Link key={column.key} to={`/tasks?status=${column.key}`} className={`tally__cell tally__cell--${column.key}`}>
            <span className="tally__number">{String(column.count).padStart(2, '0')}</span>
            <span className="tally__label">
              {column.label}
              <span>{share(column.count)}%</span>
            </span>
          </Link>
        ))}
      </div>

      <div
        className="tally__bar"
        role="img"
        aria-label={`${summary.pending} pending, ${summary.inProgress} in progress, ${summary.completed} completed`}
      >
        {total === 0 ? (
          <span className="tally__bar-empty" />
        ) : (
          columns.map((column) => (
            <span
              key={column.key}
              className={`tally__bar-seg tally__bar-seg--${column.key}`}
              style={{ flexGrow: column.count }}
            />
          ))
        )}
      </div>

      <p className="tally__notes">
        <span>{summary.isAllTasks ? `${pluralize(total, 'task')} across everyone` : pluralize(total, 'task')}</span>
        {summary.overdue > 0 ? (
          <Link to="/tasks?overdue=true" className="tally__alert">
            {summary.overdue} overdue
          </Link>
        ) : (
          <span>Nothing overdue</span>
        )}
        <Link to="/tasks?sortBy=DueDate&sortDescending=false">{summary.dueThisWeek} due this week</Link>
      </p>
    </section>
  )
}
