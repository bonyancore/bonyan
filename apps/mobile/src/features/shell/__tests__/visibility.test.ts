import assert from 'node:assert/strict';
import { describe, it } from 'node:test';

import {
  isModuleEnabled,
  isModuleReadOnly,
  visibleCreateActions,
  visibleTabs,
} from '@/features/shell/visibility';

const FOREMAN = ['planning.site_request.create', 'planning.site_request.view'];
const ADMIN = ['planning.site_request.create', 'procurement.purchase_request.create'];

describe('module entitlement status', () => {
  it('treats Active, Trial and ReadOnly as enabled', () => {
    assert.equal(isModuleEnabled('Active'), true);
    assert.equal(isModuleEnabled('Trial'), true);
    assert.equal(isModuleEnabled('ReadOnly'), true);
  });

  it('treats NotEnabled and Suspended as disabled', () => {
    assert.equal(isModuleEnabled('NotEnabled'), false);
    assert.equal(isModuleEnabled('Suspended'), false);
  });

  it('treats a missing module as disabled', () => {
    assert.equal(isModuleEnabled(null), false);
    assert.equal(isModuleEnabled(undefined), false);
    assert.equal(isModuleEnabled(''), false);
  });

  it('flags ReadOnly separately so writes can be hidden', () => {
    assert.equal(isModuleReadOnly('ReadOnly'), true);
    assert.equal(isModuleReadOnly('Active'), false);
  });
});

describe('shell tab visibility', () => {
  it('shows both tabs to a user with no restricted tabs', () => {
    assert.deepEqual(
      visibleTabs([]).map((tab) => tab.key),
      ['home', 'projects'],
    );
  });

  it('keeps the tab order stable for every role', () => {
    assert.deepEqual(
      visibleTabs(FOREMAN).map((tab) => tab.key),
      visibleTabs(ADMIN).map((tab) => tab.key),
    );
  });
});

describe('create sheet visibility', () => {
  const planningOn = () => true;
  const planningOff = () => false;

  it('offers the material request to a foreman when planning is enabled', () => {
    assert.deepEqual(
      visibleCreateActions(FOREMAN, planningOn).map((action) => action.key),
      ['material-request'],
    );
  });

  it('hides the material request without planning.site_request.create', () => {
    assert.deepEqual(visibleCreateActions([], planningOn), []);
  });

  it('hides the material request when the planning module is off', () => {
    assert.deepEqual(visibleCreateActions(FOREMAN, planningOff), []);
  });

  it('hides the material request when the module is read-only', () => {
    const readOnly = () => isModuleEnabled('ReadOnly') && !isModuleReadOnly('ReadOnly');
    assert.deepEqual(visibleCreateActions(FOREMAN, readOnly), []);
  });

  it('never offers an action the role cannot use', () => {
    for (const action of visibleCreateActions(ADMIN, planningOn)) {
      assert.ok(ADMIN.includes(action.permission));
    }
  });
});
