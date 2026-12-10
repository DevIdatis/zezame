/**
 * Capa flotante de los controles de formulario propios (BL-27). Se abre en la «top layer»
 * del navegador (Popover API) para que no la recorten los diálogos con overflow ni las
 * transformaciones de sus animaciones; sin soporte, queda en position: fixed.
 */
let nextId = 0;
export const uniqueId = (prefix: string) => `${prefix}-${++nextId}`;

export function placePopover(anchor: HTMLElement, pop: HTMLElement, matchWidth = true): void {
  const r = anchor.getBoundingClientRect();
  const vw = window.innerWidth;
  const vh = window.innerHeight;
  Object.assign(pop.style, { position: 'fixed', margin: '0', inset: 'auto' });
  if (matchWidth) pop.style.minWidth = `${r.width}px`;
  const h = pop.offsetHeight;
  const w = pop.offsetWidth;
  const spaceBelow = vh - r.bottom;
  const top = spaceBelow >= h + 8 || spaceBelow >= r.top ? r.bottom + 4 : r.top - h - 4;
  const left = Math.min(Math.max(8, r.left), Math.max(8, vw - w - 8));
  pop.style.top = `${Math.max(8, top)}px`;
  pop.style.left = `${left}px`;
}

/** Muestra la capa, la coloca y la mantiene pegada al control; devuelve la función para soltarla. */
export function attachPopover(
  host: HTMLElement,
  anchor: HTMLElement,
  pop: HTMLElement,
  close: () => void,
  matchWidth = true,
): () => void {
  const showable = pop as HTMLElement & { showPopover?: () => void };
  try {
    showable.showPopover?.();
  } catch {
    /* ya abierta o sin soporte */
  }
  const place = () => placePopover(anchor, pop, matchWidth);
  const outside = (e: Event) => {
    if (!host.contains(e.target as Node)) close();
  };
  place();
  document.addEventListener('pointerdown', outside, true);
  window.addEventListener('scroll', place, true);
  window.addEventListener('resize', place);
  return () => {
    document.removeEventListener('pointerdown', outside, true);
    window.removeEventListener('scroll', place, true);
    window.removeEventListener('resize', place);
  };
}

export const POPOVER_CLASS =
  'z-50 rounded-lg border border-border bg-popover text-popover-foreground shadow-lg p-1';
