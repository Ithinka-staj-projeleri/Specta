import { DOCUMENT_STATUS, formatSize } from './knowledge-base';

describe('knowledge base model', () => {
    it('formats file sizes in Turkish', () => {
        expect(formatSize(512)).toBe('512 B');
        expect(formatSize(48 * 1024)).toBe('48 KB');
        expect(formatSize(2.4 * 1024 * 1024)).toBe('2,4 MB');
    });

    it('labels every document status', () => {
        expect(DOCUMENT_STATUS.Indexed.label).toBe('Hazır');
        expect(DOCUMENT_STATUS.Failed.tone).toBe('warn');
    });
});
