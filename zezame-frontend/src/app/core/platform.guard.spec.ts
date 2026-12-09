import { TestBed } from '@angular/core/testing';
import { ActivatedRouteSnapshot, RouterStateSnapshot, UrlTree } from '@angular/router';
import { BehaviorSubject, firstValueFrom, isObservable, of } from 'rxjs';
import { testProviders } from '../../testing/test-providers';
import { AuthService } from './services/auth.service';
import { organizationMemberGuard, platformAdminGuard } from './platform.guard';
import { User } from './models';
import { OrganizationRole } from './enum/organization-role.enum';

const member: User = { id: '1', email: 'o@x.com', fullName: 'O', organizationId: 'org', role: OrganizationRole.Owner };
const platformAdmin: User = { id: '2', email: 'p@x.com', fullName: 'P', organizationId: '', role: 0, isPlatformAdmin: true };

describe('platform guards', () => {
  const user$ = new BehaviorSubject<User | null>(null);

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [...testProviders, { provide: AuthService, useValue: { resolvedUser$: user$ } }],
    });
  });

  async function run(guard: typeof platformAdminGuard): Promise<true | string> {
    const result = TestBed.runInInjectionContext(() =>
      guard({} as ActivatedRouteSnapshot, {} as RouterStateSnapshot),
    );
    const value = await firstValueFrom(isObservable(result) ? result : of(result));
    return value instanceof UrlTree ? value.toString() : (value as true);
  }

  it('lets only platform admins into the platform panel', async () => {
    user$.next(platformAdmin);
    expect(await run(platformAdminGuard)).toBe(true);
    user$.next(member);
    expect(await run(platformAdminGuard)).toBe('/dashboard');
    user$.next(null);
    expect(await run(platformAdminGuard)).toBe('/main');
  });

  it('sends a platform admin without organization from the dashboard to the panel', async () => {
    user$.next(platformAdmin);
    expect(await run(organizationMemberGuard)).toBe('/platform');
    user$.next(member);
    expect(await run(organizationMemberGuard)).toBe(true);
  });
});
