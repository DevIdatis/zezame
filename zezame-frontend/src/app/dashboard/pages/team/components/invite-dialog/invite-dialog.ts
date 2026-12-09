import { Component, computed, inject, input, output, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { LucideAngularModule, UserPlus, X } from 'lucide-angular';
import { InvitationService } from 'services/invitation.service';
import { AssignableRole, InvitationSendResult, SeatUsage } from '../../../../../core/models';
import { apiErrorMessage } from '../../../../../core/api-error';
import { ROLE_INFO } from '../../team-labels';

@Component({
  selector: 'app-invite-dialog',
  imports: [ReactiveFormsModule, LucideAngularModule],
  templateUrl: './invite-dialog.html',
})
export class InviteDialog {
  private readonly invitations = inject(InvitationService);
  private readonly fb = inject(FormBuilder);

  readonly open = input(false);
  readonly roles = input<AssignableRole[]>([]);
  readonly seats = input<SeatUsage | null>(null);

  readonly closed = output<void>();
  readonly invited = output<InvitationSendResult>();

  readonly icons = { UserPlus, X };
  readonly roleInfo = ROLE_INFO;

  readonly saving = signal(false);
  readonly error = signal('');
  readonly noSeats = computed(() => {
    const available = this.seats()?.available;
    return available !== null && available !== undefined && available <= 0;
  });

  readonly form = this.fb.nonNullable.group({
    email: ['', [Validators.required, Validators.email, Validators.maxLength(120)]],
    role: ['Employee' as AssignableRole, [Validators.required]],
  });

  close(): void {
    if (this.saving()) return;
    this.form.reset({ email: '', role: 'Employee' });
    this.error.set('');
    this.closed.emit();
  }

  submit(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    this.saving.set(true);
    this.error.set('');
    const { email, role } = this.form.getRawValue();
    this.invitations.create({ email: email.trim(), role }).subscribe({
      next: (res) => {
        this.saving.set(false);
        this.invited.emit(res);
        this.close();
      },
      error: (e) => {
        this.saving.set(false);
        this.error.set(apiErrorMessage(e, 'No se pudo crear la invitación.'));
      },
    });
  }
}
