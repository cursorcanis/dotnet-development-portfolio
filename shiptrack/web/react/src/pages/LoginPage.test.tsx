import { describe, expect, it, vi } from 'vitest'
import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter } from 'react-router'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { AuthProvider } from '../auth/AuthContext'
import { StatusBadge } from '../components/ui'
import { LoginPage } from './LoginPage'

function renderLogin() {
  vi.spyOn(globalThis, 'fetch').mockResolvedValue(new Response('[]', { status: 200 }))
  return render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <AuthProvider>
        <MemoryRouter>
          <LoginPage />
        </MemoryRouter>
      </AuthProvider>
    </QueryClientProvider>,
  )
}

describe('LoginPage', () => {
  it('fills in a demo account', async () => {
    renderLogin()
    await userEvent.click(screen.getByRole('button', { name: 'Use Dispatcher' }))
    expect(screen.getByLabelText('Email')).toHaveValue('dispatcher@shiptrack.local')
    expect(screen.getByLabelText('Password')).toHaveValue('Passw0rd!')
  })

  it('switches to the registration form', async () => {
    renderLogin()
    await userEvent.click(screen.getByRole('button', { name: 'Create an account' }))
    expect(screen.getByLabelText('Display name')).toBeInTheDocument()
  })
})

describe('StatusBadge', () => {
  it('renders a human label', () => {
    render(<StatusBadge status="OutForDelivery" />)
    expect(screen.getByText('Out for delivery')).toHaveClass('badge-outfordelivery')
  })
})
