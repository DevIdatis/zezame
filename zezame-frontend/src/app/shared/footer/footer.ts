import { Component } from '@angular/core';
import { RouterLink } from '@angular/router';
import { LucideAngularModule, Heart } from 'lucide-angular';

@Component({
  selector: 'app-footer',
  imports: [LucideAngularModule, RouterLink],
  templateUrl: './footer.html',
  styleUrl: './footer.scss',
})
export class Footer {
  Heart = Heart;
  currentYear = new Date().getFullYear();
}
