import { useRef, useState, type DragEvent } from 'react'
import { Link } from 'react-router'
import { ApiError } from '../api/client'
import { useImportTasks } from '../api/hooks'
import { useAuth } from '../auth/useAuth'
import { ErrorNotice } from '../components/States'
import { saveFile } from '../lib/download'
import { pluralize } from '../lib/format'
import { useDocumentTitle } from '../lib/useDocumentTitle'

const MAX_BYTES = 1024 * 1024
const ACCEPTED = /\.(csv|json)$/i

const COLUMNS: { name: string; note: string }[] = [
  { name: 'Title', note: 'Required. Up to 200 characters.' },
  { name: 'Description', note: 'Optional notes.' },
  { name: 'Status', note: 'Pending, In progress or Completed. Default Pending.' },
  { name: 'Priority', note: 'Low, Medium, High or Critical. Default Medium.' },
  { name: 'DueDate', note: 'Like 2026-12-31 or 2026-12-31T17:00:00Z (UTC).' },
  { name: 'Category', note: 'An existing category name, e.g. Work.' },
  { name: 'AssignedTo', note: 'Email of the assignee.' },
]

const TEMPLATE =
  'Title,Description,Status,Priority,DueDate,Category,AssignedTo\r\n' +
  'Renew passport,Photos first,Pending,High,2026-12-31,Personal,\r\n' +
  'Read chapter 4,,In progress,Medium,,Learning,\r\n'

/** "row 3" (normalised by the API client) back to "Row 3". */
const rowLabel = (key: string) => key.charAt(0).toUpperCase() + key.slice(1)

export function ImportPage() {
  useDocumentTitle('Import')
  const { isAdmin } = useAuth()
  const input = useRef<HTMLInputElement>(null)
  const [file, setFile] = useState<File | null>(null)
  const [problem, setProblem] = useState<string>()
  const [dragging, setDragging] = useState(false)
  const importTasks = useImportTasks()

  const error = importTasks.error instanceof ApiError ? importTasks.error : null
  const rowErrors = error ? Object.entries(error.fieldErrors).filter(([key]) => key !== 'file') : []
  const fileError = problem ?? error?.field('file')

  const uploading = importTasks.isPending

  function choose(next: File | undefined) {
    // reset() would hide a running upload without cancelling it, and re-enable Import: a second
    // click would then file the same tasks twice. The file stays put until the upload finishes.
    if (uploading) return
    importTasks.reset()
    setFile(null)
    // Keep the native input in step with the chosen file. Otherwise, after a rejected drop it still
    // holds the earlier file, and picking that same file again fires no change event.
    if (input.current) input.current.value = ''
    if (!next) return
    if (!ACCEPTED.test(next.name)) return setProblem('Choose a .csv or .json file.')
    if (next.size > MAX_BYTES) return setProblem('The file is larger than 1 MB.')
    setProblem(undefined)
    setFile(next)
  }

  function handleDrop(event: DragEvent<HTMLElement>) {
    event.preventDefault()
    setDragging(false)
    choose(event.dataTransfer.files[0])
  }

  return (
    <div className="page">
      <Link to="/tasks" className="link detail__back">
        ← All tasks
      </Link>
      <header className="page-head">
        <div>
          <span className="eyebrow">Import</span>
          <h1 className="display">
            File a <em>stack</em>
          </h1>
        </div>
      </header>

      <div className="import">
        <section className="stack" aria-label="Upload">
          <label
            className={`tray${dragging ? ' tray--over' : ''}${file ? ' tray--ready' : ''}`}
            onDragOver={(e) => {
              e.preventDefault()
              setDragging(true)
            }}
            onDragLeave={() => setDragging(false)}
            onDrop={handleDrop}
          >
            <input
              ref={input}
              type="file"
              className="sr-only"
              accept=".csv,.json,text/csv,application/json"
              onChange={(e) => choose(e.target.files?.[0])}
              disabled={uploading}
              aria-describedby="tray-hint"
            />
            <span className="tray__eyebrow">In-tray</span>
            {file ? (
              <span className="tray__file">
                {file.name} <span className="muted">· {Math.max(1, Math.round(file.size / 1024))} KB</span>
              </span>
            ) : (
              <span className="tray__prompt">Drop a .csv or .json file here, or click to choose one</span>
            )}
            <span id="tray-hint" className="tray__hint">
              Up to 1,000 tasks and 1 MB. Files exported from this ledger import back as they are.
            </span>
          </label>

          {fileError && (
            <p className="field__error" role="alert">
              {fileError}
            </p>
          )}

          <div className="entry-form__actions">
            <button
              type="button"
              className="btn btn--primary"
              disabled={!file || uploading}
              onClick={() => file && importTasks.mutate(file)}
            >
              {uploading ? 'Filing…' : 'Import tasks'}
            </button>
            {file && (
              <button type="button" className="btn btn--ghost" disabled={uploading} onClick={() => choose(undefined)}>
                Clear
              </button>
            )}
          </div>

          {importTasks.isSuccess && (
            <output className="import__done">
              <span className="import__count">{pluralize(importTasks.data.imported, 'task')} filed.</span>
              <Link to="/tasks" className="link">
                See them in the ledger →
              </Link>
            </output>
          )}

          {rowErrors.length > 0 && (
            <div className="notice import__errors" role="alert">
              <p>Nothing was imported. Fix these and try again:</p>
              <ul>
                {rowErrors.map(([row, messages]) => (
                  <li key={row}>
                    <strong>{rowLabel(row)}</strong> {messages.join(' ')}
                  </li>
                ))}
              </ul>
            </div>
          )}
          {error && !error.field('file') && rowErrors.length === 0 && <ErrorNotice error={error} />}
        </section>

        <aside className="import__guide" aria-label="File format">
          <h2 className="import__guide-title">What the file should look like</h2>
          <p className="muted">
            A header row, then one task per row. Only <strong>Title</strong> is required; other columns are optional and
            extra columns are ignored. JSON files hold a list of objects with the same names.
          </p>
          <dl className="columns">
            {COLUMNS.map((c) => (
              <div key={c.name}>
                <dt>{c.name}</dt>
                <dd>
                  {c.name === 'AssignedTo' ? assignedToNote(isAdmin) : c.note}
                </dd>
              </div>
            ))}
          </dl>
          <button
            type="button"
            className="btn"
            onClick={() => saveFile(new Blob([TEMPLATE], { type: 'text/csv' }), 'tasks-template.csv')}
          >
            Download a CSV template
          </button>
        </aside>
      </div>
    </div>
  )
}

function assignedToNote(isAdmin: boolean) {
  return isAdmin
    ? 'Email of any user. Empty means you.'
    : 'Leave empty (or use your own email): tasks you import are yours.'
}
