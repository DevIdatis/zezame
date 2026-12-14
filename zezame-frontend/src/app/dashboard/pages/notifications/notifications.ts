import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { SelectField, type SelectOption } from '../../../shared/form-controls';
import {
  LucideAngularModule,
  Bell,
  BellOff,
  Check,
  CheckCheck,
  ChevronLeft,
  ChevronRight,
  Clock,
  ClipboardList,
  Info,
  Mail,
  MailOpen,
  Pencil,
  ShieldCheck,
  Trash2,
  Users,
  LucideIconData,
} from 'lucide-angular';
import { NotificationService } from 'services/notification.service';
import { AppNotification, NotificationBulkAction, NotificationCategory } from '../../../core/models';
import { apiErrorMessage } from '../../../core/api-error';

interface CategoryOption {
  id: NotificationCategory | null;
  label: string;
}

const CATEGORY_META: Record<NotificationCategory, { label: string; icon: LucideIconData; color: string }> = {
  Timer: { label: 'Temporizador', icon: Clock, color: 'yellow' },
  Corrections: { label: 'Correcciones', icon: Pencil, color: 'cyan' },
  Tasks: { label: 'Tareas y proyectos', icon: ClipboardList, color: 'lime' },
  Team: { label: 'Equipo', icon: Users, color: 'purple' },
  Security: { label: 'Seguridad', icon: ShieldCheck, color: 'coral' },
  General: { label: 'General', icon: Info, color: 'coral' },
};

/**
 * Página de notificaciones: todas, con filtros (sin leer y tipo), paginadas. Cada una lleva a lo
 * que avisa, y se pueden marcar como leídas o no leídas y borrar, de una en una o varias a la vez.
 */
@Component({
  selector: 'app-notifications',
  imports: [LucideAngularModule, SelectField],
  templateUrl: './notifications.html',
})
export class Notifications implements OnInit {
  private service = inject(NotificationService);
  private router = inject(Router);

  readonly icons = { Bell, BellOff, Check, CheckCheck, ChevronLeft, ChevronRight, Mail, MailOpen, Trash2 };
  readonly pageSize = 20;

  readonly categories: CategoryOption[] = [
    { id: null, label: 'Todos los tipos' },
    ...(Object.keys(CATEGORY_META) as NotificationCategory[]).map((id) => ({ id, label: CATEGORY_META[id].label })),
  ];
  // Para el desplegable de la app (app-select): «Todos los tipos» es el valor vacío.
  readonly categoryOptions: SelectOption[] = this.categories.map((c) => ({ value: c.id ?? '', label: c.label }));

  readonly items = signal<AppNotification[]>([]);
  readonly total = signal(0);
  readonly unread = signal(0);
  readonly page = signal(1);
  readonly unreadOnly = signal(false);
  readonly category = signal<NotificationCategory | null>(null);
  readonly loading = signal(true);
  readonly error = signal('');
  readonly selected = signal<ReadonlySet<string>>(new Set());
  readonly confirmDelete = signal(false);
  readonly busy = signal(false);

  readonly pages = computed(() => Math.max(1, Math.ceil(this.total() / this.pageSize)));
  readonly selectedCount = computed(() => this.selected().size);
  readonly allSelected = computed(() => this.items().length > 0 && this.items().every((n) => this.selected().has(n.id)));
  readonly rangeLabel = computed(() => {
    if (this.total() === 0) return '';
    const from = (this.page() - 1) * this.pageSize + 1;
    return `${from}–${Math.min(this.total(), from + this.items().length - 1)} de ${this.total()}`;
  });

  ngOnInit(): void {
    this.load();
  }

  load(): void {
    this.loading.set(true);
    this.error.set('');
    this.service
      .page({ page: this.page(), pageSize: this.pageSize, unread: this.unreadOnly(), category: this.category() })
      .subscribe({
        next: (res) => {
          // Si al borrar se vacía la última página, se vuelve a la anterior.
          if (res.items.length === 0 && res.total > 0 && this.page() > 1) {
            this.page.set(Math.ceil(res.total / this.pageSize));
            this.load();
            return;
          }
          this.items.set(res.items);
          this.total.set(res.total);
          this.unread.set(res.unread);
          this.selected.set(new Set());
          this.confirmDelete.set(false);
          this.loading.set(false);
        },
        error: (err) => {
          this.error.set(apiErrorMessage(err, 'No se han podido cargar las notificaciones.'));
          this.loading.set(false);
        },
      });
  }

  setUnreadOnly(value: boolean): void {
    if (this.unreadOnly() === value) return;
    this.unreadOnly.set(value);
    this.page.set(1);
    this.load();
  }

  setCategory(value: string): void {
    this.category.set((value || null) as NotificationCategory | null);
    this.page.set(1);
    this.load();
  }

  goTo(page: number): void {
    if (page < 1 || page > this.pages() || page === this.page()) return;
    this.page.set(page);
    this.load();
  }

  meta(n: AppNotification) {
    return CATEGORY_META[n.category ?? 'General'] ?? CATEGORY_META.General;
  }

  /** Abre lo que avisa (y la marca como leída). */
  open(n: AppNotification): void {
    if (!n.isRead) this.setRead(n, true);
    if (n.link) this.router.navigateByUrl(n.link);
  }

  toggleRead(n: AppNotification): void {
    this.setRead(n, !n.isRead);
  }

  private setRead(n: AppNotification, read: boolean): void {
    const call = read ? this.service.markRead(n.id) : this.service.markUnread(n.id);
    call.subscribe({
      next: () => {
        this.items.update((list) => list.map((x) => (x.id === n.id ? { ...x, isRead: read } : x)));
        this.unread.update((c) => Math.max(0, c + (read ? -1 : 1)));
        // Con el filtro «Sin leer», la que se lee sale de la lista.
        if (read && this.unreadOnly()) this.load();
      },
      error: (err) => this.error.set(apiErrorMessage(err, 'No se ha podido actualizar la notificación.')),
    });
  }

  remove(n: AppNotification): void {
    this.service.delete(n.id).subscribe({
      next: () => this.load(),
      error: (err) => this.error.set(apiErrorMessage(err, 'No se ha podido borrar la notificación.')),
    });
  }

  toggleSelected(id: string): void {
    this.selected.update((set) => {
      const next = new Set(set);
      if (next.has(id)) next.delete(id);
      else next.add(id);
      return next;
    });
    this.confirmDelete.set(false);
  }

  toggleAll(): void {
    this.selected.set(this.allSelected() ? new Set() : new Set(this.items().map((n) => n.id)));
    this.confirmDelete.set(false);
  }

  bulk(action: NotificationBulkAction): void {
    const ids = [...this.selected()];
    if (ids.length === 0 || this.busy()) return;
    this.busy.set(true);
    this.service.bulk(action, ids).subscribe({
      next: () => {
        this.busy.set(false);
        this.load();
      },
      error: (err) => {
        this.busy.set(false);
        this.error.set(apiErrorMessage(err, 'No se ha podido completar la acción.'));
      },
    });
  }

  markAll(): void {
    this.service.markAllRead().subscribe({
      next: () => this.load(),
      error: (err) => this.error.set(apiErrorMessage(err, 'No se han podido marcar como leídas.')),
    });
  }

  when(iso: string): string {
    const date = new Date(iso);
    const diff = Date.now() - date.getTime();
    const min = Math.floor(diff / 60000);
    if (min < 1) return 'ahora';
    if (min < 60) return `hace ${min} min`;
    const h = Math.floor(min / 60);
    if (h < 24) return `hace ${h} h`;
    return date.toLocaleString('es-ES', { day: 'numeric', month: 'short', year: 'numeric', hour: '2-digit', minute: '2-digit' });
  }
}
