import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter } from 'react-router'
import { describe, expect, it, vi } from 'vitest'
import type { Task } from '../api/types'
import { TaskCard } from './TaskCard'

const task: Task = {
  id: 't1',
  title: 'Prepare slides',
  description: 'For Monday',
  status: 'Pending',
  priority: 'High',
  dueDate: '2026-12-01T12:00:00Z',
  category: { id: 'c1', name: 'Work', color: '#E4572E' },
  assignedTo: { id: 'u1', fullName: 'Sara Khan', email: 'sara@example.com' },
  createdBy: { id: 'u1', fullName: 'Sara Khan', email: 'sara@example.com' },
  createdAt: '2026-11-20T00:00:00Z',
  updatedAt: '2026-11-20T00:00:00Z',
  completedAt: null,
  isOverdue: true,
}

const renderCard = (props: Partial<Parameters<typeof TaskCard>[0]> = {}) =>
  render(
    <MemoryRouter>
      <TaskCard task={task} {...props} />
    </MemoryRouter>,
  )

describe('TaskCard', () => {
  it('shows title, category, priority, due date and the late stamp', () => {
    renderCard()
    expect(screen.getByRole('link', { name: 'Prepare slides' })).toHaveAttribute('href', '/tasks/t1')
    expect(screen.getByText('Work')).toBeInTheDocument()
    expect(screen.getByRole('img', { name: 'High priority' })).toBeInTheDocument()
    expect(screen.getByText(/^Due /)).toBeInTheDocument()
    expect(screen.getByText('Late')).toBeInTheDocument()
  })

  it('advances the status when the stamp is clicked', async () => {
    const onStatusChange = vi.fn()
    renderCard({ onStatusChange })

    await userEvent.click(screen.getByRole('button', { name: /Mark as in progress/ }))

    expect(onStatusChange).toHaveBeenCalledWith(task, 'InProgress')
  })

  it('shows the assignee only when asked', () => {
    renderCard()
    expect(screen.queryByTitle('Assigned to Sara Khan')).not.toBeInTheDocument()
    renderCard({ showAssignee: true })
    expect(screen.getByTitle('Assigned to Sara Khan')).toBeInTheDocument()
  })
})
