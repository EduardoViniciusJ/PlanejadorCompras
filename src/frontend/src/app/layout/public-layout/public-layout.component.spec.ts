import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';

import { PublicLayoutComponent } from './public-layout.component';

describe('PublicLayoutComponent', () => {
  beforeEach(async () => {
    localStorage.clear();
    localStorage.setItem('planejador-theme', 'dark');

    await TestBed.configureTestingModule({
      imports: [PublicLayoutComponent],
      providers: [provideRouter([])],
    }).compileComponents();
  });

  afterEach(() => {
    localStorage.clear();
    document.documentElement.removeAttribute('data-theme');
    document.documentElement.removeAttribute('data-app-theme');
    document.documentElement.style.colorScheme = '';
  });

  it('should link the header actions to login and registration', async () => {
    const fixture = TestBed.createComponent(PublicLayoutComponent);
    fixture.detectChanges();
    await fixture.whenStable();

    const element = fixture.nativeElement as HTMLElement;
    const hrefs = Array.from(element.querySelectorAll('header a')).map((link) =>
      link.getAttribute('href'),
    );

    expect(hrefs).toContain('/login');
    expect(hrefs).toContain('/cadastro');
  });

  it('should link to the repository and not to a pricing section', async () => {
    const fixture = TestBed.createComponent(PublicLayoutComponent);
    fixture.detectChanges();
    await fixture.whenStable();

    const element = fixture.nativeElement as HTMLElement;
    const hrefs = Array.from(element.querySelectorAll('a')).map((link) => link.getAttribute('href'));

    expect(hrefs).toContain('https://github.com/EduardoViniciusJ/PlanejadorCompras');
    expect(hrefs.some((href) => href?.includes('#precos'))).toBe(false);
    expect(element.textContent).not.toContain('Preços');
  });

  it('should not link segment pages or guides from the footer', async () => {
    const fixture = TestBed.createComponent(PublicLayoutComponent);
    fixture.detectChanges();
    await fixture.whenStable();

    const footer = (fixture.nativeElement as HTMLElement).querySelector('footer');
    const hrefs = Array.from(footer?.querySelectorAll('a') ?? []).map((link) =>
      link.getAttribute('href'),
    );

    expect(footer?.textContent).not.toContain('Guias');
    expect(footer?.textContent).not.toContain('Para quem');
    expect(hrefs.some((href) => href?.startsWith('/para-'))).toBe(false);
  });

  it('should toggle and persist the theme', async () => {
    const fixture = TestBed.createComponent(PublicLayoutComponent);
    fixture.detectChanges();
    await fixture.whenStable();

    expect(document.documentElement.getAttribute('data-theme')).toBe('claude-dark');

    const toggle = (fixture.nativeElement as HTMLElement).querySelector<HTMLButtonElement>(
      '.theme-toggle',
    );
    toggle?.click();
    fixture.detectChanges();
    await fixture.whenStable();

    expect(document.documentElement.getAttribute('data-theme')).toBe('claude');
    expect(document.documentElement.getAttribute('data-app-theme')).toBe('light');
    expect(localStorage.getItem('planejador-theme')).toBe('light');
  });
});
