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

  // The API serialises EffectiveEntitlementStatus as a number:
  // NotEnabled=0, Trial=1, Active=2, ReadOnly=3, Suspended=4.
  // Comparing only against names hid every module-gated action for every user.
  it('treats the numeric Active code (2) as enabled', () => {
    assert.equal(isModuleEnabled(2), true);
  });

  it('treats the numeric Trial (1) and ReadOnly (3) codes as enabled', () => {
    assert.equal(isModuleEnabled(1), true);
    assert.equal(isModuleEnabled(3), true);
  });

  it('treats NotEnabled (0) and Suspended (4) as disabled', () => {
    assert.equal(isModuleEnabled(0), false);
    assert.equal(isModuleEnabled(4), false);
  });

  it('accepts numeric strings as well as numbers', () => {
    assert.equal(isModuleEnabled('2'), true);
    assert.equal(isModuleEnabled('0'), false);
    assert.equal(isModuleReadOnly('3'), true);
    assert.equal(isModuleReadOnly(3), true);
    assert.equal(isModuleReadOnly(2), false);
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
