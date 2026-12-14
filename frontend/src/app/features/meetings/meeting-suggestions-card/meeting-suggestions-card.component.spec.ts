import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { MeetingSuggestion, MeetingSuggestions } from './meeting-suggestions';
import { MeetingSuggestionsCardComponent } from './meeting-suggestions-card.component';

// "Asistanın önerileri" against docs/automations.md → 4.2: nothing when there is nothing to show, each suggestion with
// "Ekle" and "Çıkar", "Ekle" telling the minutes to load again.

const URL = '/api/v1/projects/7/meetings/3/suggestions';

function item(fields: Partial<MeetingSuggestion> = {}): MeetingSuggestion {
  return {
    index: 0, type: 'Action', title: 'Raporu hazırla', description: null, owner: { userId: null, name: 'Ali Veli' },
    dueDate: '2026-12-12', evidence: 'Ali raporu cumaya hazırlayacak.', warnings: [], state: 'Pending', openIssue: null,
    ...fields,
  };
}

function card(fields: Partial<MeetingSuggestions> = {}): MeetingSuggestions {
  return {
    runId: 1, status: 'Done', summary: null, items: [item()], lastError: null, canRetry: false,
    createdAt: '2026-12-10T08:00:00Z', completedAt: '2026-12-10T08:00:05Z', ...fields,
  };
}

describe('MeetingSuggestionsCardComponent', () => {
  let fixture: ComponentFixture<MeetingSuggestionsCardComponent>;
  let http: HttpTestingController;
  let added: number;

  function render(answer: MeetingSuggestions | null, readOnly = false): void {
    fixture = TestBed.createComponent(MeetingSuggestionsCardComponent);
    fixture.componentRef.setInput('projectId', 7);
    fixture.componentRef.setInput('meetingId', 3);
    fixture.componentRef.setInput('readOnly', readOnly);
    added = 0;
    fixture.componentInstance.added.subscribe(() => added++);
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
      imports: [MeetingSuggestionsCardComponent],
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('shows nothing when there is nothing to show', () => {
    render(null);

    expect(el().querySelector('.card')).toBeNull();
  });

  it('shows each suggestion with its owner and evidence', () => {
    render(card());

    expect(el().textContent).toContain('Raporu hazırla');
    expect(el().textContent).toContain('Sorumlu: Ali Veli');
    expect(el().querySelector('.evidence')!.textContent).toContain('Ali raporu cumaya hazırlayacak.');
    expect(button('Ekle')).toBeDefined();
    expect(button('Çıkar')).toBeDefined();
  });

  it('adds a suggestion and tells the minutes', () => {
    render(card());

    button('Ekle')!.click();
    http.expectOne({ method: 'POST', url: `${URL}/items/0/add` })
      .flush(card({ items: [item({ state: 'Added', openIssue: { id: 9, code: 'AK-004' } })] }));
    fixture.detectChanges();

    expect(added).toBe(1);
    expect(el().textContent).toContain('Eklendi · AK-004');
    expect(button('Ekle')).toBeUndefined();
  });

  it('has no buttons when the project takes no records', () => {
    render(card(), true);

    expect(button('Ekle')).toBeUndefined();
    expect(button('Kalanları kapat')).toBeUndefined();
  });

  it('offers retry when it failed', () => {
    render(card({ status: 'Failed', items: [], lastError: 'Yapay zekâ servisine ulaşılamadı.', canRetry: true }));

    expect(el().textContent).toContain('Yapay zekâ servisine ulaşılamadı.');
    expect(button('Tekrar dene')).toBeDefined();
  });
});
