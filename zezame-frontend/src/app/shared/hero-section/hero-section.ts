import { Component, inject } from '@angular/core';
import { AuthModalService } from '../../core/services/auth-modal.service';
import { FloatingShapes } from '../floating-shapes/floating-shapes';
import { LucideAngularModule, Play, ArrowRight, CircleCheck } from 'lucide-angular';

@Component({
  selector: 'app-hero-section',
  imports: [FloatingShapes, LucideAngularModule],
  templateUrl: './hero-section.html',
  styleUrl: './hero-section.scss',
})
export class HeroSection {
  readonly modal = inject(AuthModalService);
  Play = Play;
  ArrowRight = ArrowRight;
  CircleCheck = CircleCheck;
  benefits: string[] = ['Plan gratuito sin tarjeta', 'Listo en minutos', 'Informes exportables'];

  days: string[] = ['Lun', 'Mar', 'Mié', 'Jue', 'Vie', 'Sáb', 'Dom'];

  activityHeights: number[] = [65, 80, 45, 90, 75, 30, 20];
}
