import { BadgeTone } from '../../../shared/components/status-badge/status-badge.component';

/**
 * GET /api/v1/knowledge-base/status — what the page may offer. available: the AI service has the knowledge base;
 * askEnabled: the company allows questions; manageEnabled: the user may add and remove documents.
 */
export interface KnowledgeBaseStatus {
    available: boolean;
    askEnabled: boolean;
    manageEnabled: boolean;
}

export type KnowledgeDocumentStatus = 'Indexed' | 'Failed';

export interface KnowledgeDocument {
    id: number;
    title: string;
    fileName: string;
    sizeBytes: number;
    status: KnowledgeDocumentStatus;
    /** Passages in the search index. */
    chunkCount: number;
    characterCount: number;
    /** Longer than the index takes: only the beginning was indexed. */
    truncated: boolean;
    createdBy: { id: number; fullName: string };
    createdAt: string;
    indexedAt: string | null;
}

/** POST /api/v1/knowledge-base/ask — found is false when the documents do not answer; nothing is saved. */
export interface KnowledgeAnswer {
    found: boolean;
    answer: string | null;
    sources: KnowledgeSource[];
    warnings: string[];
    modelName: string;
}

export interface KnowledgeSource {
    documentId: number;
    title: string;
    fileName: string;
    /** The passage the answer used. */
    excerpt: string;
}

export const MAX_QUESTION = 2000;
export const KNOWLEDGE_ACCEPT = '.txt,.md,.docx';

export const DOCUMENT_STATUS: Record<KnowledgeDocumentStatus, { label: string; tone: BadgeTone }> = {
    Indexed: { label: 'Hazır', tone: 'ok' },
    Failed: { label: 'İşlenemedi', tone: 'warn' },
};

/** "512 B", "48 KB", "2,4 MB". */
export function formatSize(bytes: number): string {
    if (bytes < 1024) return `${bytes} B`;
    if (bytes < 1024 * 1024) return `${Math.round(bytes / 1024)} KB`;
    return `${(bytes / 1024 / 1024).toLocaleString('tr-TR', { maximumFractionDigits: 1 })} MB`;
}
