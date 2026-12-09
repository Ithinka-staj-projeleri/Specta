import { askAdmins, newRequestBlockedMessage, permissionNames, splitPermissionName } from './permission';

describe('permissions on screen', () => {
  it('lists names in the fixed order, or says there are none', () => {
    expect(permissionNames(['Approval', 'Analysis'])).toBe('Talep Açma, Onay');
    expect(permissionNames([])).toBe('Yetki yok');
    expect(permissionNames(undefined, 'Yetkisiz')).toBe('Yetkisiz');
  });

  it('says whom to ask, like the API', () => {
    expect(askAdmins(['Deniz Aydın', 'Mert Kaya'])).toBe('Şirket yöneticinizden isteyin: Deniz Aydın, Mert Kaya.');
    expect(askAdmins([])).toBe('Şirket yöneticinizden isteyin.');
    expect(newRequestBlockedMessage(['Mert Kaya']))
      .toBe('Talep açmak için «Talep Açma» yetkisi gerekir. Şirket yöneticinizden isteyin: Mert Kaya.');
  });

  it('splits a refusal around the permission name', () => {
    expect(splitPermissionName('Bu adım için «Test» yetkisi gerekir.'))
      .toEqual({ before: 'Bu adım için ', name: 'Test', after: ' yetkisi gerekir.' });
    expect(splitPermissionName('Proje aktif değil.')).toEqual({ before: 'Proje aktif değil.', name: null, after: '' });
  });
});
