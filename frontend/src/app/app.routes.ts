import { Routes } from '@angular/router';
import { authGuard, changePasswordGuard, guestGuard, layoutChildGuard, tenantAdminGuard } from './core/auth/auth.guard';
import { LayoutComponent } from './core/layout/layout/layout.component';

export const routes: Routes = [
    {
        path: 'login',
        canActivate: [guestGuard],
        loadComponent: () => import('./features/identity/login-page.component').then(m => m.LoginPageComponent),
    },
    {
        path: 'forgot-password',
        canActivate: [guestGuard],
        loadComponent: () => import('./features/identity/forgot-password-page/forgot-password-page.component').then(m => m.ForgotPasswordPageComponent),
    },
    {
        // Opened from an e-mail (docs/email-invitations.md): no guard, someone else may be signed in on this browser.
        path: 'set-password',
        loadComponent: () => import('./features/identity/set-password-page/set-password-page.component').then(m => m.SetPasswordPageComponent),
    },
    {
        path: 'change-password',
        canActivate: [changePasswordGuard],
        loadComponent: () => import('./features/identity/change-password-page/change-password-page.component').then(m => m.ChangePasswordPageComponent),
    },
    {
        path: '',
        component: LayoutComponent,
        canActivate: [authGuard],
        canActivateChild: [layoutChildGuard],
        children: [
            { path: '', pathMatch: 'full', redirectTo: 'dashboard' },
            { path: 'dashboard', loadComponent: () => import('./features/dashboard/dashboard-page.component').then(m => m.DashboardPageComponent) },
            // Faz 8: requests and projects are one list; the old Talepler address opens its tab (docs/work-items.md → 8).
            { path: 'my-work-items', loadComponent: () => import('./features/work-items/my-work-items-page/my-work-items-page.component').then(m => m.MyWorkItemsPageComponent) },
            { path: 'requests/new', loadComponent: () => import('./features/projects/project-form/project-form.component').then(m => m.ProjectFormComponent) },
            { path: 'requests', pathMatch: 'full', redirectTo: '/projects?view=requests' },
            { path: 'projects/:projectId/edit', loadComponent: () => import('./features/projects/project-form/project-form.component').then(m => m.ProjectFormComponent) },
            { path: 'projects/:projectId', loadComponent: () => import('./features/projects/project-detail/project-detail.component').then(m => m.ProjectDetailComponent) },
            { path: 'projects', loadComponent: () => import('./features/projects/project-list/project-list.component').then(m => m.ProjectListComponent) },
            { path: 'requirements', loadComponent: () => import('./features/requirements/requirements-page.component').then(m => m.RequirementsPageComponent) },
            { path: 'risks', loadComponent: () => import('./features/risks/risks-page.component').then(m => m.RisksPageComponent) },
            { path: 'open-issues', loadComponent: () => import('./features/open-issues/open-issues-page.component').then(m => m.OpenIssuesPageComponent) },
            { path: 'meetings', loadComponent: () => import('./features/meetings/meetings-page.component').then(m => m.MeetingsPageComponent) },
            { path: 'users/:userId', loadComponent: () => import('./features/identity/user-profile-page/user-profile-page.component').then(m => m.UserProfilePageComponent) },
            { path: 'automations', loadComponent: () => import('./features/automations/automations-page/automations-page.component').then(m => m.AutomationsPageComponent) },
            { path: 'knowledge-base', loadComponent: () => import('./features/knowledge-base/knowledge-base-page/knowledge-base-page.component').then(m => m.KnowledgeBasePageComponent) },
      { path: 'notifications', loadComponent: () => import('./features/notifications/notifications-page.component').then(m => m.NotificationsPageComponent) },
            // Süreç İyileştirme was removed (RemoveProcessImprovements); its proposals are projects with the same id.
            { path: 'process-improvements/:id', redirectTo: 'projects/:id' },
            { path: 'process-improvements', redirectTo: 'projects' },
            // Faz 6 · T5 (docs/multi-tenancy.md → Ekranlar). layoutChildGuard keeps the Platform Administrator on /platform.
            { path: 'platform/tenants', loadComponent: () => import('./features/tenants/tenant-list-page/tenant-list-page.component').then(m => m.TenantListPageComponent) },
            { path: 'admin/users', canActivate: [tenantAdminGuard], loadComponent: () => import('./features/identity/user-admin-page/user-admin-page.component').then(m => m.UserAdminPageComponent) },
            { path: 'admin/integrations', canActivate: [tenantAdminGuard], loadComponent: () => import('./features/integrations/integrations-page/integrations-page.component').then(m => m.IntegrationsPageComponent) },
            { path: 'admin/settings', canActivate: [tenantAdminGuard], loadComponent: () => import('./features/tenants/tenant-settings-page/tenant-settings-page.component').then(m => m.TenantSettingsPageComponent) },
            { path: 'admin/project-templates/:id', canActivate: [tenantAdminGuard], loadComponent: () => import('./features/work-items/project-template-editor/project-template-editor.component').then(m => m.ProjectTemplateEditorComponent) },
            { path: 'admin/project-templates', canActivate: [tenantAdminGuard], loadComponent: () => import('./features/work-items/project-template-list-page/project-template-list-page.component').then(m => m.ProjectTemplateListPageComponent) },
            { path: 'admin/labels', canActivate: [tenantAdminGuard], loadComponent: () => import('./features/work-items/label-admin-page/label-admin-page.component').then(m => m.LabelAdminPageComponent) },
            { path: 'admin/risk-categories', canActivate: [tenantAdminGuard], loadComponent: () => import('./features/risks/risk-category-admin-page/risk-category-admin-page.component').then(m => m.RiskCategoryAdminPageComponent) },
            { path: 'admin/requirement-types', canActivate: [tenantAdminGuard], loadComponent: () => import('./features/requirements/requirement-type-admin-page/requirement-type-admin-page.component').then(m => m.RequirementTypeAdminPageComponent) },
            { path: 'admin/request-fields', canActivate: [tenantAdminGuard], loadComponent: () => import('./features/projects/custom-fields/custom-field-admin-page/custom-field-admin-page.component').then(m => m.CustomFieldAdminPageComponent) },
        ],
    },
    { path: '**', redirectTo: '' },
];