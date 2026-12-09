import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { AzureDevOpsService } from './azure-devops.service';

// The endpoints of docs/azure-devops.md → 6.

describe('AzureDevOpsService', () => {
    let service: AzureDevOpsService;
    let http: HttpTestingController;

    beforeEach(() => {
        TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
        service = TestBed.inject(AzureDevOpsService);
        http = TestBed.inject(HttpTestingController);
    });

    afterEach(() => http.verify());

    it('saves the connection with an empty token as null, so the saved one is kept', () => {
        service.saveConnection({ organizationUrl: 'https://dev.azure.com/ornek', token: null, isActive: true }).subscribe();

        const request = http.expectOne('/api/v1/integrations/azure-devops');
        expect(request.request.method).toBe('PUT');
        expect(request.request.body).toEqual({ organizationUrl: 'https://dev.azure.com/ornek', token: null, isActive: true });
        request.flush({});
    });

    it('uses the project and task addresses', () => {
        service.workItemTypes('2222').subscribe();
        service.saveLink(7, { azureProjectId: '2222', workItemType: 'Task', areaPath: null, sendExistingItems: true }).subscribe();
        service.removeLink(7).subscribe();
        service.sync(7).subscribe();
        service.sendWorkItem(7, 12).subscribe();

        http.expectOne('/api/v1/integrations/azure-devops/projects/2222/work-item-types').flush([]);
        expect(http.expectOne(r => r.method === 'PUT' && r.url === '/api/v1/projects/7/azure-devops').request.body.sendExistingItems).toBe(true);
        http.expectOne('/api/v1/projects/7/azure-devops/remove').flush(null);
        http.expectOne('/api/v1/projects/7/azure-devops/sync').flush({ pushed: 0, pulled: 0, failed: 0 });
        http.expectOne('/api/v1/projects/7/work-items/12/azure-devops').flush({});
    });
});
