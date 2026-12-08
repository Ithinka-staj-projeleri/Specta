import { MyWorkItem, myWorkItemLink } from './my-work-item';

function row(): MyWorkItem {
  return {
    project: { id: 7, code: '14', name: 'Depo', status: 'Active' },
    id: 42, code: 'GRV-003', title: 'Stok ekranı', status: 'Todo', statusCategory: 'NotStarted', priority: 'None',
    dueDate: null, isOverdue: false, isBlocked: false, requiresApproval: false, milestoneName: null,
  };
}

describe('myWorkItemLink', () => {
  it('opens a project item on the project\'s Görevler tab with its panel', () => {
    expect(myWorkItemLink(row())).toEqual({ path: ['/projects', 7], query: { tab: 'work-items', id: 42 } });
  });
});
