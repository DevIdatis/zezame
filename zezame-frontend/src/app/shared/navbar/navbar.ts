import { Component, inject } from '@angular/core';
import { Router } from '@angular/router';
import { LucideAngularModule, Clock, Menu } from 'lucide-angular';
import { LoginRegister } from '../../auth/login-register/login-register';
import { AuthModalService } from '../../core/services/auth-modal.service';

@Component({
  selector: 'app-navbar',
  imports: [LucideAngularModule, LoginRegister],
  templateUrl: './navbar.html',
  styleUrl: './navbar.scss',
})
export class Navbar {
  private router = inject(Router);
  Clock = Clock;
  Menu = Menu;
  readonly modal = inject(AuthModalService);
  isOpen = false;

  handleLogin(): void {
    this.modal.close();
    this.router.navigate(['/dashboard']);
  }

  openLogin(): void {
    this.modal.openLogin();
  }

  openSignUp(): void {
    this.modal.openSignUp();
  }
}
