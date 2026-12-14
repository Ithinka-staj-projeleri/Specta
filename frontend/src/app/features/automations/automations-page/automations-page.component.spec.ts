import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { Automation, AutomationList } from '../automation';
import { AutomationsPageComponent } from './automations-page.component';

// "Otomasyonlar" against docs/automations.md → 5: the catalog with what each one does, the switch only for the company
// administrator, and the runs.

function automation(fields: Partial<Automation> = {}): Automation {
  return {
    kind: 'RequestTriage', name: 'Talep ön değerlendirmesi', description: 'Yeni talebi okur.',
    trigger: 'Talep açıldığında (Değerlendirmede)', does: ['Eksik bilgiyi sorar'], never: ['Talebi değiştirmez'],
    isEnabled: false, monthRunCount: 3, monthTokens: 1200, lastRunAt: null, ...fields,
  };
}

function list(fields: Partial<AutomationList> = {}): AutomationList {
  return { aiAvailable: true, aiUnavailableReason: null, canEdit: true, items: [automation()], ...fields };
}

describe('AutomationsPageComponent', () => {
  let fixture: ComponentFixture<AutomationsPageComponent>;
  let http: HttpTestingController;

  async function render(answer: AutomationList): Promise<void> {
    fixture = TestBed.createComponent(AutomationsPageComponent);
    fixture.detectChanges();
    http.expectOne('/api/v1/automations').flush(answer);
    http.expectOne((r) => r.url === '/api/v1/automations/runs').flush({
      items: [{
        id: 1, kind: 'RequestTriage', status: 'Done', project: { id: 4, code: '21', name: 'Şoför ekranı' }, meeting: null,
        summary: 'Bir bilgi eksik: Kaç kişi?', lastError: null, resolution: null, modelName: 'm',
        createdAt: '2026-12-10T08:00:00Z', completedAt: '2026-12-10T08:00:05Z',
      }],
      totalCount: 1,
    });
    await fixture.whenStable();
    fixture.detectChanges();
  }

  function el(): HTMLElement {
    return fixture.nativeElement as HTMLElement;
  }

  function toggle(): HTMLInputElement {
    return el().querySelector<HTMLInputElement>('.switch input')!;
  }

  beforeEach(() => {
    TestBed.configureTestingModule({
      imports: [AutomationsPageComponent],
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    });
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('shows the automation with what it does and never does, and the runs', async () => {
    await render(list());

    expect(el().textContent).toContain('Talep ön değerlendirmesi');
    expect(el().textContent).toContain('Eksik bilgiyi sorar');
    expect(el().textContent).toContain('Talebi değiştirmez');
    expect(el().textContent).toContain('Bu ay 3 çalıştırma');
    expect(el().textContent).toContain('Bir bilgi eksik: Kaç kişi?');
  });

  it('switches an automation on for the company administrator', async () => {
    await render(list());

    toggle().checked = true;
    toggle().dispatchEvent(new Event('change'));
    const request = http.expectOne({ method: 'PUT', url: '/api/v1/automations/RequestTriage' });
    expect(request.request.body).toEqual({ isEnabled: true });
    request.flush(automation({ isEnabled: true }));
    fixture.detectChanges();

    expect(el().querySelector('.card.on')).not.toBeNull();
  });

  it('cannot be switched by others and says why the assistant is off', async () => {
    await render(list({ canEdit: false, aiAvailable: false, aiUnavailableReason: 'Yapay zekâ yardımcıları şirketiniz için kapalı.' }));

    expect(toggle().disabled).toBe(true);
    expect(el().querySelector('.notice')!.textContent).toContain('şirketiniz için kapalı');
  });
});
