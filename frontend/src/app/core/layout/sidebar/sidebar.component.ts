import { Component, computed, inject, signal } from '@angular/core';
import { RouterLink, RouterLinkActive } from '@angular/router';
import { AuthService } from '../../auth/auth.service';
import { NAV_ICONS, NAV_ICON_FALLBACK } from './nav-icons';

export interface NavItem { path: string; label: string; }
export interface NavGroup { title: string; items: NavItem[]; }

const WORK_GROUPS: NavGroup[] = [
  {
    title: 'Çalışma', items: [
      { path: '/dashboard', label: 'Gösterge Paneli' },
      { path: '/my-work-items', label: 'Görevlerim' },
      { path: '/projects', label: 'Projeler' },
    ]
  },
  {
    title: 'Proje Kayıtları', items: [
      { path: '/requirements', label: 'Gereksinimler' },
      { path: '/risks', label: 'Risk Yönetimi' },
      { path: '/open-issues', label: 'Açık Konular' },
      { path: '/meetings', label: 'Toplantı Tutanakları' },
      { path: '/knowledge-base', label: 'Bilgi Bankası' },
      { path: '/automations', label: 'Otomasyonlar' },
    ]
  },
];

const TENANT_ADMIN_GROUP: NavGroup = {
  title: 'Yönetim', items: [
    { path: '/admin/users', label: 'Kullanıcılar' },
    { path: '/admin/request-fields', label: 'Talep Alanları' },
    { path: '/admin/labels', label: 'Etiketler' },
    { path: '/admin/requirement-types', label: 'Gereksinim Türleri' },
    { path: '/admin/risk-categories', label: 'Risk Kategorileri' },
    { path: '/admin/project-templates', label: 'Proje Şablonları' },
    { path: '/admin/integrations', label: 'Entegrasyonlar' },
    { path: '/admin/settings', label: 'Şirket Ayarları' },
  ]
};

const PLATFORM_GROUP: NavGroup = {
  title: 'Platform', items: [
    { path: '/platform/tenants', label: 'Şirketler' },
  ]
};

/** Where the browser remembers that the menu is narrowed to its icons. */
const COLLAPSED_KEY = 'specta.sidebar.collapsed';

/** The menu for who is signed in (docs/multi-tenancy.md → Ekranlar): the Platform Administrator sees only "Şirketler". */
export function navGroupsFor(user: { isPlatformAdmin: boolean; isTenantAdmin: boolean }): NavGroup[] {
  if (user.isPlatformAdmin) return [PLATFORM_GROUP];
  return user.isTenantAdmin ? [...WORK_GROUPS, TENANT_ADMIN_GROUP] : WORK_GROUPS;
}

@Component({
  selector: 'app-sidebar',
  imports: [RouterLink, RouterLinkActive],
  host: { '[class.collapsed]': 'collapsed()' },
  templateUrl: './sidebar.component.html',
  styleUrl: './sidebar.component.scss',
})
export class SidebarComponent {
  private readonly auth = inject(AuthService);

  protected readonly collapsed = signal(localStorage.getItem(COLLAPSED_KEY) === 'true');

  protected iconOf(path: string): string {
    return NAV_ICONS[path] ?? NAV_ICON_FALLBACK;
  }

  protected toggle(): void {
    this.collapsed.update(value => !value);
    localStorage.setItem(COLLAPSED_KEY, String(this.collapsed()));
  }

  protected readonly groups = computed(() => navGroupsFor({
    isPlatformAdmin: this.auth.isPlatformAdmin(),
    isTenantAdmin: this.auth.isTenantAdmin(),
  }));

  /** Under the product name: the signed-in user's company; the Platform Administrator has none. */
  protected readonly subtitle = computed(() =>
    this.auth.isPlatformAdmin() ? 'Platform Yönetimi' : this.auth.user()?.tenant?.name ?? '');
}
