import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ApplicationRef } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { AzureDevOpsProjectStore } from './azure-devops-project.store';
import { AzureDevOpsProjectLink, AzureDevOpsWorkItemLink } from './models/azure-devops';

const LINK_URL = '/api/v1/projects/7/azure-devops';
const ITEMS_URL = '/api/v1/projects/7/azure-devops/work-items';

const link = (over: Partial<AzureDevOpsProjectLink> = {}): AzureDevOpsProjectLink => ({
    available: true, linked: true, azureProjectId: '2222', azureProjectName: 'Agile Proje', workItemType: 'User Story',
    areaPath: null, pending: 0, synced: 1, failed: 0, connectionError: null, ...over,
});

const item = (workItemId: number, over: Partial<AzureDevOpsWorkItemLink> = {}): AzureDevOpsWorkItemLink => ({
    workItemId, externalId: 1000 + workItemId, url: null, externalState: 'New', status: 'Synced', lastSyncedAt: null,
    lastError: null, ...over,
});

describe('AzureDevOpsProjectStore', () => {
    let store: AzureDevOpsProjectStore;
    let http: HttpTestingController;

    beforeEach(() => {
        TestBed.configureTestingModule({
            providers: [provideHttpClient(), provideHttpClientTesting(), AzureDevOpsProjectStore],
        });
        store = TestBed.inject(AzureDevOpsProjectStore);
        http = TestBed.inject(HttpTestingController);
    });

    afterEach(() => http.verify());

    async function settle(): Promise<void> {
        TestBed.inject(ApplicationRef).tick();
        await Promise.resolve();
    }

    it('reads nothing before the project is known', async () => {
        await settle();
        http.expectNone(LINK_URL);
        expect(store.available()).toBe(false);
    });

    it('loads the tasks\' links when the company is connected and finds them by task', async () => {
        store.projectId.set(7);
        await settle();
        http.expectOne(LINK_URL).flush(link());
        await settle();
        http.expectOne(ITEMS_URL).flush([item(1), item(2, { status: 'Failed' })]);
        await settle();

        expect(store.linked()).toBe(true);
        expect(store.byWorkItem().get(2)?.status).toBe('Failed');
        expect(store.byWorkItem().get(3)).toBeUndefined();
    });

    it('shows nothing and reads no tasks when the company has no active connection', async () => {
        store.projectId.set(7);
        await settle();
        http.expectOne(LINK_URL).flush(link({ available: false, linked: false }));
        await settle();

        http.expectNone(ITEMS_URL);
        expect(store.available()).toBe(false);
        expect(store.byWorkItem().size).toBe(0);
    });

    it('stays hidden when the link cannot be read', async () => {
        store.projectId.set(7);
        await settle();
        http.expectOne(LINK_URL).flush({ title: 'Hata' }, { status: 500, statusText: 'Server Error' });
        await settle();

        expect(store.available()).toBe(false);
    });

    it('reads both again on reload', async () => {
        store.projectId.set(7);
        await settle();
        http.expectOne(LINK_URL).flush(link());
        await settle();
        http.expectOne(ITEMS_URL).flush([]);

        store.reload();
        await settle();
        http.expectOne(LINK_URL).flush(link({ pending: 1 }));
        await settle();
        http.expectOne(ITEMS_URL).flush([item(5, { status: 'Pending', externalId: null })]);
        await settle();

        expect(store.byWorkItem().get(5)?.status).toBe('Pending');
    });
});
