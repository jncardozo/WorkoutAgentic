import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { AuthApi } from '../../core/auth-api';
import { HttpErrorResponse } from '@angular/common/http';
import { Observable } from 'rxjs';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { StudentNavigation } from '../../core/student-navigation';

@Component({
  selector: 'app-auth-page', imports: [FormsModule, RouterLink],
  templateUrl: './auth-page.html', styleUrl: './auth-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AuthPage {
  private readonly auth = inject(AuthApi);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly navigation = inject(StudentNavigation);
  readonly mode = this.route.snapshot.data['mode'] as 'login' | 'register' | 'forgot' | 'reset' | 'request';
  private readonly invitationParams = new URLSearchParams(this.route.snapshot.fragment ?? '');
  readonly invitationToken = this.invitationParams.get('invitation') ?? '';
  readonly hasInvitation = /^[a-fA-F0-9]{64}$/.test(this.invitationToken) && !!this.invitationParams.get('email');
  readonly accessOnly = this.mode === 'request' || (this.mode === 'register' && !this.hasInvitation);
  readonly title = computed(() => this.accessOnly ? 'Solicitá acceso' : ({ login: 'Iniciá sesión', register: 'Creá tu cuenta de alumno',
    forgot: 'Recuperá tu cuenta', reset: 'Elegí una nueva contraseña', request: 'Solicitá acceso' })[this.mode]);
  name = '';
  email = this.mode === 'register' ? this.invitationParams.get('email') ?? ''
    : this.mode === 'reset' ? this.route.snapshot.queryParamMap.get('email') ?? '' : '';
  password = '';
  confirmation = '';
  readonly busy = signal(false);
  readonly error = signal('');
  readonly message = signal('');
  readonly passwordVisible = signal(false);
  readonly motionPaused = signal(false);
  readonly requestUrl = signal<string | null>(null);
  readonly contactEmail = signal<string | null>(null);
  readonly loadingAccess = signal(this.accessOnly);

  constructor() {
    if (this.accessOnly) this.auth.accessRequestInfo().pipe(takeUntilDestroyed()).subscribe({
      next: info => {
        this.requestUrl.set(info.requestUrl);
        this.contactEmail.set(info.contactEmail);
        this.loadingAccess.set(false);
      },
      error: () => {
        this.loadingAccess.set(false);
        this.error.set('No pudimos cargar los datos de contacto. Volvé a intentar en unos minutos.');
      },
    });
  }

  submit(): void {
    if (this.busy() || this.accessOnly) return;
    this.error.set(''); this.message.set('');
    if ((this.mode === 'register' || this.mode === 'reset') && this.password !== this.confirmation) {
      this.error.set('Las contraseñas no coinciden.'); return;
    }
    this.busy.set(true);
    const operation: Observable<unknown> = this.mode === 'register' ? this.auth.register(this.name, this.email, this.password, this.invitationToken)
      : this.mode === 'forgot' ? this.auth.forgotPassword(this.email)
        : this.mode === 'reset' ? this.auth.resetPassword(this.email, this.route.snapshot.queryParamMap.get('token') ?? '', this.password)
          : this.auth.login(this.email, this.password);
    operation.subscribe({
      next: () => {
        this.busy.set(false); this.password = this.confirmation = '';
        if (this.mode === 'forgot') this.message.set('Si la cuenta existe, recibirás un enlace para restablecer tu contraseña. Revisá también correo no deseado.');
        else if (this.mode === 'reset') {
          this.message.set('Contraseña actualizada. Ya podés iniciar sesión.');
          void this.router.navigate([], { relativeTo: this.route, queryParams: {}, replaceUrl: true });
        } else void this.router.navigateByUrl(this.navigation.landing(this.auth.account()?.studentId), { replaceUrl: true });
      },
      error: (error: unknown) => {
        this.busy.set(false);
        this.error.set(error instanceof HttpErrorResponse && error.status === 429
          ? 'Demasiados intentos. Esperá un minuto antes de volver a probar.'
          : error instanceof HttpErrorResponse && typeof error.error?.title === 'string'
            ? error.error.title : 'No pudimos completar la solicitud. Revisá tu conexión e intentá nuevamente.');
      },
    });
  }
}
