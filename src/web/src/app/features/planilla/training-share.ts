import { ChangeDetectionStrategy, Component, DestroyRef, ElementRef, InjectionToken, computed, effect, inject, input, signal, untracked, viewChild } from '@angular/core';
import { PlanillaConfirmadaVista } from '../../core/planilla-api';
import { MUSCLE_ZONES, MuscleZone, buildShareSvg, parseDurationMinutes, renderSharePng } from './training-share-image';

export const SHARE_PNG_RENDERER = new InjectionToken<typeof renderSharePng>('SHARE_PNG_RENDERER', {
  providedIn: 'root', factory: () => renderSharePng,
});

@Component({
  selector: 'app-training-share',
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './training-share.html',
  styleUrl: './training-share.scss',
})
export class TrainingShare {
  readonly plan = input.required<PlanillaConfirmadaVista>();
  readonly zones = MUSCLE_ZONES;
  readonly selectedZones = signal<MuscleZone[]>([]);
  readonly duration = signal('');
  readonly durationError = computed(() => this.duration().trim() !== '' && parseDurationMinutes(this.duration()) === null
    ? 'Ingresá una duración en minutos enteros, entre 1 y 1440, o dejala vacía.' : null);
  readonly lightBackground = signal(false);
  readonly isOpen = signal(false);
  readonly preparing = signal(false);
  readonly sharing = signal(false);
  readonly error = signal<string | null>(null);
  readonly message = signal<string | null>(null);
  readonly file = signal<File | null>(null);
  readonly svg = computed(() => buildShareSvg(this.plan(), this.selectedZones(), parseDurationMinutes(this.duration())));
  readonly previewUrl = computed(() => `data:image/svg+xml;charset=utf-8,${encodeURIComponent(this.svg())}`);
  readonly canShare = computed(() => {
    const file = this.file();
    return !!file && typeof navigator.share === 'function' && typeof navigator.canShare === 'function'
      && navigator.canShare({ files: [file] });
  });
  private readonly dialog = viewChild.required<ElementRef<HTMLDialogElement>>('shareDialog');
  private readonly launchButton = viewChild.required<ElementRef<HTMLButtonElement>>('launchButton');
  private generation = 0;
  private readonly renderPng = inject(SHARE_PNG_RENDERER);

  constructor() {
    effect(() => {
      this.plan();
      untracked(() => {
        this.generation++;
        if (this.dialog().nativeElement.open) this.dialog().nativeElement.close();
        this.isOpen.set(false);
        this.selectedZones.set([]);
        this.duration.set('');
        this.file.set(null);
        this.error.set(null);
        this.message.set(null);
      });
    });
    effect(() => {
      const open = this.isOpen();
      const svg = this.svg();
      const invalid = this.durationError();
      const id = this.plan().id;
      untracked(() => {
        const version = ++this.generation;
        this.file.set(null);
        this.error.set(null);
        this.message.set(null);
        this.preparing.set(open && !invalid);
        if (!open || invalid) return;
        void this.renderPng(svg).then(blob => {
          if (version !== this.generation) return;
          this.file.set(new File([blob], `workout-agentic-${id}.png`, { type: 'image/png' }));
          this.preparing.set(false);
        }).catch(() => {
          if (version !== this.generation) return;
          this.preparing.set(false);
          this.error.set('No pudimos generar la imagen. Volvé a intentarlo.');
        });
      });
    });
    inject(DestroyRef).onDestroy(() => {
      this.generation++;
      if (this.dialog().nativeElement.open) this.dialog().nativeElement.close();
    });
  }

  open(): void {
    this.message.set(null);
    this.dialog().nativeElement.showModal();
    this.isOpen.set(true);
  }

  close(event?: Event): void {
    event?.preventDefault();
    event?.stopPropagation();
    if (this.sharing()) return;
    this.dialog().nativeElement.close();
    this.isOpen.set(false);
    this.generation++;
    this.file.set(null);
  }

  onClosed(): void {
    this.isOpen.set(false);
    this.generation++;
    this.file.set(null);
    this.launchButton().nativeElement.focus({ preventScroll: true });
  }

  toggleZone(zone: MuscleZone): void {
    if (this.sharing()) return;
    this.selectedZones.update(zones => zones.includes(zone) ? zones.filter(item => item !== zone) : [...zones, zone]);
  }

  download(): void {
    const file = this.file();
    if (!file || this.sharing() || this.preparing() || this.durationError()) return;
    const url = URL.createObjectURL(file);
    const link = document.createElement('a');
    link.href = url;
    link.download = file.name;
    document.body.appendChild(link);
    link.click();
    link.remove();
    // Keep the URL alive while mobile browsers start their download.
    setTimeout(() => URL.revokeObjectURL(url), 60_000);
    this.message.set('Imagen descargada. Agregala como foto o sticker a tu historia.');
  }

  async share(): Promise<void> {
    const file = this.file();
    if (!file || !this.canShare() || this.sharing() || this.preparing() || this.durationError()) return;
    this.sharing.set(true);
    this.error.set(null);
    this.message.set(null);
    const version = this.generation;
    try {
      // The PNG is prepared beforehand to preserve the click's user activation.
      await navigator.share({ files: [file] });
      if (version === this.generation) this.message.set('Imagen compartida.');
    } catch (error: unknown) {
      const cancelled = typeof error === 'object' && error !== null && 'name' in error && error.name === 'AbortError';
      if (version === this.generation && !cancelled) {
        this.error.set('No se pudo compartir desde este navegador. Podés descargar el PNG y agregarlo a tu historia.');
      }
    } finally {
      this.sharing.set(false);
    }
  }
}
