import { TestBed } from '@angular/core/testing';
import { testProviders } from '../../../../testing/test-providers';
import { Plan, PlatformOrganizationDetail } from '../../../core/models';
import { PlatformOrganizationPage } from './organization';

const free: Plan = {
  code: 'free', name: 'Gratis', description: '', isPerSeat: false, maxSeats: 5,
  monthlyPrice: 0, yearlyPrice: null, currency: 'EUR', isFree: true,
};
const starter: Plan = { ...free, code: 'starter', name: 'Starter', isPerSeat: true, maxSeats: 25, monthlyPrice: 1.23, isFree: false };

function detail(billed: boolean, status: 'Active' | 'Canceled' = 'Active'): PlatformOrganizationDetail {
  return {
    organization: {
      id: 'org', name: 'Acme', isActive: true, createdAt: '2026-12-01T00:00:00Z', ownerName: 'O', ownerEmail: 'o@x.com',
      planCode: 'starter', planName: 'Starter', status, seats: 3, billed, activeUsers: 2,
    },
    subscription: {
      plan: starter, effectivePlan: starter, status, billingPeriod: 'Monthly', seats: 3,
      currentPeriodStart: '2026-12-01T00:00:00Z', currentPeriodEnd: null, trialEndsAt: null, cancelAtPeriodEnd: false,
      usage: { limit: 3, activeUsers: 2, pendingInvitations: 0, available: 1, overLimit: false, planCode: 'starter', planName: 'Starter' },
      canManageBilling: false, paymentsEnabled: false,
    },
    members: [],
    activity: { projects: 0, timeEntriesLast30Days: 0, lastTimeEntryAt: null, pendingInvitations: 0 },
    recentAudit: [],
  };
}

describe('PlatformOrganizationPage', () => {
  let page: PlatformOrganizationPage;

  beforeEach(async () => {
    await TestBed.configureTestingModule({ imports: [PlatformOrganizationPage], providers: [...testProviders] }).compileComponents();
    page = TestBed.createComponent(PlatformOrganizationPage).componentInstance;
    page.plans.set([free, starter]);
  });

  it('does not allow manual plan changes while Stripe is billing the organization', () => {
    page.detail.set(detail(true));
    expect(page.managedByStripe()).toBeTrue();
    page.detail.set(detail(true, 'Canceled'));
    expect(page.managedByStripe()).toBeFalse();
    page.detail.set(detail(false));
    expect(page.managedByStripe()).toBeFalse();
  });

  it('requires a reason to suspend and valid seats to assign a plan', () => {
    page.detail.set(detail(false));
    page.openDialog('suspend');
    expect(page.canSubmit()).toBeFalse();
    page.reason.set('Impago reiterado');
    expect(page.canSubmit()).toBeTrue();

    page.openDialog('plan');
    expect(page.planCode()).toBe('starter');
    expect(page.seats()).toBe(3);
    page.reason.set('Cortesía comercial');
    page.setSeats('26');
    expect(page.canSubmit()).toBeFalse();
    page.setSeats('10');
    expect(page.canSubmit()).toBeTrue();
    page.selectPlan('free');
    page.setSeats('');
    expect(page.canSubmit()).toBeTrue();

    page.openDialog('reactivate');
    expect(page.canSubmit()).toBeTrue();
  });
});
