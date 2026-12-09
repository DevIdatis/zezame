import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { PricingSection } from './pricing-section';
import { Plan } from '../../core/models';

const plan = (p: Partial<Plan>): Plan => ({
  code: 'starter', name: 'X', description: '', isPerSeat: false, maxSeats: 10,
  monthlyPrice: 29, yearlyPrice: null, currency: 'EUR', isFree: false, ...p,
} as Plan);

describe('PricingSection', () => {
  let c: PricingSection;
  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    c = TestBed.createComponent(PricingSection).componentInstance;
  });

  it('formatea precios en euros y el plan gratuito', () => {
    expect(c.price(plan({ isFree: true, monthlyPrice: 0 }))).toBe('Gratis');
    expect(c.price(plan({ monthlyPrice: 29 })).replace(/\s/g, ' ')).toBe('29 €');
    expect(c.price(plan({ monthlyPrice: 4.5 })).replace(/\s/g, ' ')).toBe('4,50 €');
  });

  it('describe las plazas', () => {
    expect(c.seats(plan({ maxSeats: null }))).toBe('Usuarios ilimitados');
    expect(c.seats(plan({ maxSeats: 10 }))).toBe('Hasta 10 usuarios incluidos');
  });
});
