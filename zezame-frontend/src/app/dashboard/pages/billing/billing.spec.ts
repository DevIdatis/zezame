import { TestBed } from '@angular/core/testing';
import { testProviders } from '../../../../testing/test-providers';
import { Plan } from '../../../core/models';
import { Billing } from './billing';

const pro: Plan = {
  code: 'starter', name: 'Starter', description: '', isPerSeat: true, maxSeats: 25,
  monthlyPrice: 1.23, yearlyPrice: null, currency: 'EUR', isFree: false,
};
const business: Plan = { ...pro, code: 'business', maxSeats: null, monthlyPrice: 2.45 };
const yearly: Plan = { ...pro, monthlyPrice: 6, yearlyPrice: 60 };
const free: Plan = { ...pro, code: 'free', isPerSeat: false, maxSeats: 5, monthlyPrice: 0, isFree: true };

describe('Billing', () => {
  let component: Billing;

  beforeEach(async () => {
    await TestBed.configureTestingModule({ imports: [Billing], providers: [...testProviders] }).compileComponents();
    component = TestBed.createComponent(Billing).componentInstance;
  });

  it('shows per-seat prices with cents in euros', () => {
    expect(component.priceSuffix(pro)).toBe('por plaza / mes');
    expect(component.price(pro)).toContain('1,23');
    expect(component.priceSuffix(free)).toBe('para siempre');
    // Sin precio anual, el periodo anual muestra el mensual.
    component.period.set('Yearly');
    expect(component.priceSuffix(business)).toBe('por plaza / mes');
  });

  it('computes the yearly saving only when there is a yearly price', () => {
    expect(component.yearlySaving(yearly)).toBe(17);
    expect(component.yearlySaving(pro)).toBe(0);
    expect(component.yearlySaving(free)).toBe(0);
  });

  it('describes the seats of each plan', () => {
    expect(component.seatsLabel(free)).toBe('5 plazas incluidas');
    expect(component.seatsLabel(pro)).toBe('De 1 a 25 plazas');
    expect(component.seatsLabel(business)).toBe('Sin límite de plazas');
  });

  it('keeps the chosen seats between active users and the plan maximum', () => {
    component.plans.set([pro]);
    component.subscription.set({ usage: { activeUsers: 3 } } as never);
    component.setSeats(pro, 1);
    expect(component.seatsFor(pro)).toBe(3);
    component.setSeats(pro, 99);
    expect(component.seatsFor(pro)).toBe(25);
    expect(component.total(pro)).toContain('30,75');
  });
});
