import { Component, computed, inject } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { toSignal } from '@angular/core/rxjs-interop';
import { map } from 'rxjs';
import { LucideAngularModule, ArrowLeft, TriangleAlert } from 'lucide-angular';
import { LEGAL_DRAFT, LEGAL_INFO } from './legal-info';

export type LegalDoc = 'aviso-legal' | 'privacidad' | 'terminos' | 'cookies';

const TITLES: Record<LegalDoc, string> = {
  'aviso-legal': 'Aviso legal',
  privacidad: 'Política de privacidad',
  terminos: 'Términos y condiciones del servicio',
  cookies: 'Política de cookies',
};

/** Las cuatro páginas legales públicas (/legal/:doc). */
@Component({
  selector: 'app-legal-page',
  imports: [RouterLink, LucideAngularModule],
  templateUrl: './legal-page.html',
})
export class LegalPage {
  private readonly route = inject(ActivatedRoute);
  readonly info = LEGAL_INFO;
  readonly draft = LEGAL_DRAFT;
  readonly icons = { ArrowLeft, TriangleAlert };
  readonly docs = Object.entries(TITLES) as [LegalDoc, string][];

  readonly doc = toSignal(this.route.data.pipe(map((d) => d['doc'] as LegalDoc)), {
    initialValue: this.route.snapshot.data['doc'] as LegalDoc,
  });
  readonly title = computed(() => TITLES[this.doc()]);
}
