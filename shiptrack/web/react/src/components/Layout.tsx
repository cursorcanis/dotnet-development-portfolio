import { useState } from 'react'
import { Navigate, NavLink, Outlet, useLocation } from 'react-router'
import { useAuth } from '../auth/AuthContext'

export function Layout() {
  const { session, isOperations, logout } = useAuth()
  const [open, setOpen] = useState(false)

  return (
    <div className="app">
      <header className="topbar">
        <NavLink to="/" className="brand" onClick={() => setOpen(false)}>
          <span className="brand-mark" aria-hidden>▲</span> ShipTrack
        </NavLink>
        <button className="menu-toggle" aria-expanded={open} aria-controls="main-nav" onClick={() => setOpen((o) => !o)}>
          ☰<span className="sr-only">Menu</span>
        </button>
        <nav id="main-nav" className={open ? 'nav open' : 'nav'} onClick={() => setOpen(false)}>
          {session && <NavLink to="/" end>Dashboard</NavLink>}
          {session && <NavLink to="/orders/new">New shipment</NavLink>}
          {isOperations && <NavLink to="/fleet">Fleet map</NavLink>}
          <NavLink to="/track">Track</NavLink>
          <NavLink to="/status">System status</NavLink>
          {session ? (
            <button className="link" onClick={() => void logout()}>
              Sign out <small>({session.user.displayName})</small>
            </button>
          ) : (
            <NavLink to="/login">Sign in</NavLink>
          )}
        </nav>
      </header>
      <main className="content">
        <Outlet />
      </main>
      <footer className="footer">
        ShipTrack · ASP.NET Core 10 microservices · React client ·{' '}
        <a href="https://github.com/cursorcanis/dotnet-development-portfolio">source</a>
      </footer>
    </div>
  )
}

export function RequireAuth({ operations = false }: { operations?: boolean }) {
  const { session, isOperations } = useAuth()
  const location = useLocation()
  if (!session) return <Navigate to="/login" state={{ from: location.pathname }} replace />
  if (operations && !isOperations) return <Navigate to="/" replace />
  return <Outlet />
}
