import { Component, inject, signal } from '@angular/core';
import { Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { ApiService } from './core/api.service';
import { SessionService } from './core/session.service';

@Component({
  selector: 'app-root',
  imports: [RouterOutlet, RouterLink, RouterLinkActive],
  template: `
    <div class="app">
      <header class="topbar">
        <a routerLink="/" class="brand" (click)="menuOpen.set(false)"><span class="brand-mark" aria-hidden="true">▲</span> ShipTrack</a>
        <button class="menu-toggle" [attr.aria-expanded]="menuOpen()" aria-controls="main-nav" (click)="menuOpen.set(!menuOpen())">
          ☰<span class="sr-only">Menu</span>
        </button>
        <nav id="main-nav" class="nav" [class.open]="menuOpen()" (click)="menuOpen.set(false)">
          @if (session.isAuthenticated()) {
            <a routerLink="/" routerLinkActive="active" [routerLinkActiveOptions]="{ exact: true }">Dashboard</a>
            <a routerLink="/orders/new" routerLinkActive="active">New shipment</a>
          }
          @if (session.isOperations()) {
            <a routerLink="/fleet" routerLinkActive="active">Fleet map</a>
          }
          <a routerLink="/track" routerLinkActive="active">Track</a>
          <a routerLink="/status" routerLinkActive="active">System status</a>
          @if (session.user(); as user) {
            <button class="link" (click)="logout()">Sign out <small>({{ user.displayName }})</small></button>
          } @else {
            <a routerLink="/login" routerLinkActive="active">Sign in</a>
          }
        </nav>
      </header>
      <main class="content"><router-outlet /></main>
      <footer class="footer">
        ShipTrack · ASP.NET Core 10 microservices · Angular client ·
        <a href="https://github.com/cursorcanis/dotnet-development-portfolio">source</a>
      </footer>
    </div>
  `,
})
export class App {
  protected readonly session = inject(SessionService);
  protected readonly menuOpen = signal(false);
  private readonly api = inject(ApiService);
  private readonly router = inject(Router);

  logout(): void {
    const token = this.session.session()?.refreshToken;
    this.session.set(null);
    if (token) this.api.logout(token).subscribe({ error: () => undefined });
    void this.router.navigateByUrl('/login');
  }
}
