import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RequestTriage } from './request-triage';
import { RequestTriageCardComponent } from './request-triage-card.component';

// The "Ön değerlendirme" card against docs/automations.md → 5: nothing when there is nothing to say, the assistant's note
// and its suggestion, "Uygula" saving the type and telling the page, "Kapat" hiding the card.

const URL = '/api/v1/projects/7/triage';

function triage(fields: Partial<RequestTriage> = {}): RequestTriage {
  return {
    runId: 1, status: 'Done', outcome: 'Ready', message: null, suggestedType: null, duplicateOf: null, lastError: null,
    canRetry: false, createdAt: '2026-12-10T08:00:00Z', completedAt: '2026-12-10T08:00:05Z', ...fields,
  };
}

describe('RequestTriageCardComponent', () => {
  let fixture: ComponentFixture<RequestTriageCardComponent>;
  let http: HttpTestingController;
  let applied: number;

  function render(answer: RequestTriage | null, readOnly = false): void {
    fixture = TestBed.createComponent(RequestTriageCardComponent);
    fixture.componentRef.setInput('projectId', 7);
    fixture.componentRef.setInput('readOnly', readOnly);
    applied = 0;
    fixture.componentInstance.typeApplied.subscribe(() => applied++);
    fixture.detectChanges();
    http.expectOne(URL).flush(answer);
    fixture.detectChanges();
  }

  function el(): HTMLElement {
    return fixture.nativeElement as HTMLElement;
  }

  function button(text: string): HTMLButtonElement | undefined {
    return [...el().querySelectorAll<HTMLButtonElement>('button')].find((b) => b.textContent?.trim() === text);
  }

  beforeEach(() => {
    TestBed.configureTestingModule({
      imports: [RequestTriageCardComponent],
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    });
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('shows nothing when the assistant had nothing to say', () => {
    render(null);

    expect(el().querySelector('.card')).toBeNull();
  });

  it('shows the question when one thing is missing', () => {
    render(triage({ outcome: 'MissingInfo', message: 'Kaç şoför kullanacak?' }));

    expect(el().textContent).toContain('Bir bilgi eksik');
    expect(el().querySelector('.message')!.textContent).toBe('Kaç şoför kullanacak?');
    expect(button('Kapat')).toBeDefined();
  });

  it('links the request it may duplicate', () => {
    render(triage({ outcome: 'Duplicate', message: 'Aynı ekran.', duplicateOf: { id: 3, code: '19', name: 'Teslimat' } }));

    const link = el().querySelector<HTMLAnchorElement>('a')!;
    expect(link.textContent!.trim()).toBe('No 19 · Teslimat');
    expect(link.getAttribute('href')).toBe('/projects/3');
  });

  it('saves the suggested type with Uygula and tells the page', () => {
    render(triage({ suggestedType: 'Bug', message: 'Hata bildiriliyor.' }));

    button('Türü Hata yap')!.click();
    http.expectOne({ method: 'POST', url: `${URL}/apply-type` }).flush(null);
    fixture.detectChanges();

    expect(applied).toBe(1);
    expect(el().querySelector('.card')).toBeNull();
  });

  it('closes the card with Kapat', () => {
    render(triage({ outcome: 'MissingInfo', message: 'Ne zaman?' }));

    button('Kapat')!.click();
    http.expectOne({ method: 'POST', url: `${URL}/dismiss` }).flush(null);
    fixture.detectChanges();

    expect(el().querySelector('.card')).toBeNull();
    expect(applied).toBe(0);
  });

  it('offers no action on a read-only request', () => {
    render(triage({ suggestedType: 'Bug', message: 'Hata.' }), true);

    expect(el().querySelectorAll('button').length).toBe(0);
  });

  it('shows why it failed and tries again', () => {
    render(triage({ status: 'Failed', outcome: null, lastError: 'Yapay zekâ servisine ulaşılamadı.', canRetry: true }));

    expect(el().querySelector('.error')!.textContent).toContain('Yapay zekâ servisine ulaşılamadı.');
    button('Tekrar dene')!.click();
    http.expectOne({ method: 'POST', url: `${URL}/retry` }).flush(triage({ status: 'Pending', outcome: null }));
    fixture.detectChanges();

    expect(el().textContent).toContain('Asistan talebi inceliyor…');
    fixture.destroy(); // stops asking again
  });

  it('shows the error the API gives when an action fails', () => {
    render(triage({ suggestedType: 'Feature', message: 'Özellik.' }));

    button('Türü Özellik yap')!.click();
    http.expectOne(`${URL}/apply-type`).flush(
      { title: 'Çakışma', status: 409, detail: 'Bu proje şu an kayıt almıyor.' }, { status: 409, statusText: 'Conflict' });
    fixture.detectChanges();

    expect(el().querySelector('[role=alert]')!.textContent).toContain('Bu proje şu an kayıt almıyor.');
  });
});
