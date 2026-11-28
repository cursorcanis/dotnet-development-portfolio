import { TestBed } from '@angular/core/testing';
import { StatusBadge, statusLabel } from './status-badge';
import { SessionService } from '../core/session.service';

describe('StatusBadge', () => {
  it('renders a human-readable label with a status class', async () => {
    const fixture = TestBed.createComponent(StatusBadge);
    fixture.componentRef.setInput('status', 'OutForDelivery');
    await fixture.whenStable();
    const el = (fixture.nativeElement as HTMLElement).querySelector('span')!;
    expect(el.textContent).toBe('Out for delivery');
    expect(el.classList).toContain('badge-outfordelivery');
  });

  it('maps every status to a label', () => {
    expect(statusLabel('PickedUp')).toBe('Picked up');
    expect(statusLabel('InTransit')).toBe('In transit');
  });
});

describe('SessionService', () => {
  beforeEach(() => localStorage.clear());

  it('derives the operations role from the user profile', () => {
    const session = TestBed.inject(SessionService);
    expect(session.isOperations()).toBe(false);
    session.set({ accessToken: 'a', refreshToken: 'r', user: { id: '1', email: 'd@x', displayName: 'D', roles: ['Dispatcher'] } });
    expect(session.isOperations()).toBe(true);
    expect(JSON.parse(localStorage.getItem('shiptrack.session')!).user.roles).toEqual(['Dispatcher']);
  });
});
