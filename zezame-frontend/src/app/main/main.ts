import { Component } from '@angular/core';
import { Navbar } from '../shared/navbar/navbar';
import { HeroSection } from '../shared/hero-section/hero-section';
import { FeatureSection } from '../shared/feature-section/feature-section';
import { HowItWorksSection } from '../shared/how-it-works-section/how-it-works-section';
import { PricingSection } from '../shared/pricing-section/pricing-section';
import { CtaSection } from '../shared/cta-section/cta-section';
import { Footer } from '../shared/footer/footer';

@Component({
  selector: 'app-main',
  imports: [
    Navbar,
    HeroSection,
    FeatureSection,
    HowItWorksSection,
    PricingSection,
    CtaSection,
    Footer,
  ],
  templateUrl: './main.html',
  styleUrl: './main.scss',
})
export class Main {}
