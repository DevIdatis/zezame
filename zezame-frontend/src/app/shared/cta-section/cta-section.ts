import { Component, inject } from '@angular/core';
import { AuthModalService } from '../../core/services/auth-modal.service';
import { LucideAngularModule, ArrowRight, Sparkles } from 'lucide-angular';

@Component({
  selector: 'app-cta-section',
  imports: [LucideAngularModule],
  templateUrl: './cta-section.html',
  styleUrl: './cta-section.scss',
})
export class CtaSection {
  readonly modal = inject(AuthModalService);
  ArrowRight = ArrowRight;
  Sparkles = Sparkles;
}
