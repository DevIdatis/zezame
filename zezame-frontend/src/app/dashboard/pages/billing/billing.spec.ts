import { TestBed } from '@angular/core/testing';
import { testProviders } from '../../../../testing/test-providers';
import { Plan } from '../../../core/models';
import { Billing } from './billing';

const pro: Plan = {
  code: 'pro', name: 'Pro', description: '', isPerSeat: true, maxSeats: 100,
  monthlyPrice: 6, yearlyPrice: 60, currency: 'EUR', isFree: false,
};
const business: Plan = { ...pro, code: 'business', isPerSeat: false, maxSeats: null, monthlyPrice: 149, yearlyPrice: 1490 };
const free: Plan = { ...pro, code: 'free', isPerSeat: false, maxSeats: 5, monthlyPrice: 0, yearlyPrice: 0, isFree: true };

describe('Billing', () => {
  let component: Billing;

  beforeEach(async () => {
    await TestBed.configureTestingModule({ imports: [Billing], providers: [...testProviders] }).compileComponents();
    component = TestBed.createComponent(Billing).componentInstance;
  });

  it('shows per-seat or flat price for the selected period', () => {
    expect(component.priceSuffix(pro)).toBe('por plaza / mes');
    component.period.set('Yearly');
    expect(component.priceSuffix(business)).toBe('/ año');
    expect(component.price(pro)).toContain('60');
    expect(component.priceSuffix(free)).toBe('para siempre');
  });

  it('computes the yearly saving against twelve monthly payments', () => {
    expect(component.yearlySaving(pro)).toBe(17);
    expect(component.yearlySaving(free)).toBe(0);
  });

  it('describes the seats of each plan', () => {
    expect(component.seatsLabel(free)).toBe('5 plazas incluidas');
    expect(component.seatsLabel(pro)).toBe('De 1 a 100 plazas');
    expect(component.seatsLabel(business)).toBe('Plazas ilimitadas');
  });
});
