import { ToastService } from './toast.service';

describe('ToastService', () => {
  let service: ToastService;

  beforeEach(() => {
    vi.useFakeTimers();
    service = new ToastService();
  });

  afterEach(() => vi.useRealTimers());

  it('removes a confirmation by itself, and keeps an error longer', () => {
    service.success('Risk kaydedildi.');
    service.error('Sunucuya ulaşılamıyor.');

    vi.advanceTimersByTime(4000);
    expect(service.toasts().map(t => t.message)).toEqual(['Sunucuya ulaşılamıyor.']);

    vi.advanceTimersByTime(6000);
    expect(service.toasts()).toEqual([]);
  });

  it('says the same message once while it is on the screen', () => {
    service.error('Sunucuya ulaşılamıyor.');
    service.error('Sunucuya ulaşılamıyor.');

    expect(service.toasts().length).toBe(1);
  });

  it('closes a message by hand', () => {
    service.success('Kaydedildi.');
    service.dismiss(service.toasts()[0].id);

    expect(service.toasts()).toEqual([]);
  });
});
