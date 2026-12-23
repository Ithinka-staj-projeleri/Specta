/** Menu icons by path: 24×24 outline drawings, one `d` each. A new menu item without one shows a dot. */
export const NAV_ICONS: Record<string, string> = {
  '/dashboard': 'M4 4h7v9H4zM13 4h7v5h-7zM13 11h7v9h-7zM4 15h7v5H4z',
  '/my-work-items': 'M4 12a8 8 0 1 0 16 0a8 8 0 1 0-16 0M8.5 12l2.5 2.5l4.5-5',
  '/projects': 'M3 7a2 2 0 0 1 2-2h4l2 2h8a2 2 0 0 1 2 2v8a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2z',
  '/requirements': 'M9 6h11M9 12h11M9 18h11M4 6l1 1l1.5-2M4 12l1 1l1.5-2M4 18l1 1l1.5-2',
  '/risks': 'M12 4l9 16H3zM12 10v4M12 17v.01',
  '/open-issues': 'M4 5h16v11h-8l-5 4v-4H4zM12 8v3M12 13.5v.01',
  '/meetings': 'M6 3h9l4 4v14H6zM9 9h6M9 13h6M9 17h4',
  '/knowledge-base': 'M12 6c-2-1.5-5-2-8-1.5v14c3-.5 6 0 8 1.5c2-1.5 5-2 8-1.5v-14C17 4 14 4.500 12 6zM12 6v14',
  '/automations': 'M13 3L5 14h6l-1 7l8-11h-6z',
  '/admin/users': 'M6 8a3 3 0 1 0 6 0a3 3 0 1 0-6 0M3 20c0-4 2.500-6 6-6s6 2 6 6M16 5.500a3 3 0 0 1 0 5M18 14.500c2 .8 3 2.700 3 5.500',
  '/admin/request-fields': 'M4 5h16v5H4zM4 14h16v5H4zM7 7.500h3M7 16.500h3',
  '/admin/labels': 'M4 4h8l8 8l-8 8l-8-8zM8.500 8.500v.01',
  '/admin/requirement-types': 'M4 4h6v6H4zM14 4h6v6h-6zM4 14h6v6H4zM14 17h6M17 14v6',
  '/admin/risk-categories': 'M12 3l8 3v6c0 4.500-3 7.500-8 9c-5-1.500-8-4.500-8-9V6z',
  '/admin/project-templates': 'M4 4h16v5H4zM4 13h7v7H4zM15 13h5v7h-5z',
  '/admin/integrations': 'M9 3v5M15 3v5M6 8h12v3a6 6 0 0 1-12 0zM12 17v4',
  '/admin/settings': 'M4 7h9M17 7h3M4 17h3M11 17h9M13 7a2 2 0 1 0 4 0a2 2 0 1 0-4 0M7 17a2 2 0 1 0 4 0a2 2 0 1 0-4 0',
  '/platform/tenants': 'M5 21V4h9v17M14 9h5v12M3 21h18M8 8h3M8 12h3M8 16h3',
};

export const NAV_ICON_FALLBACK = 'M10 12a2 2 0 1 0 4 0a2 2 0 1 0-4 0';
