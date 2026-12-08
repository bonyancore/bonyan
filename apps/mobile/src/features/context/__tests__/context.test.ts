import assert from 'node:assert/strict';
import { describe, it } from 'node:test';

import type { CostCodeSummary, WorkPackageSummary, ZoneSummary } from '../../../core/api/contracts';
import { queryKeys } from '../../../core/query/keys';
import { filterActiveZones, filterCostCodes, filterWorkPackages } from '../model';

describe('queryKeys tenant/user isolation', () => {
  it('produces distinct keys for different tenants and users', () => {
    const a = queryKeys.projects.list('tenant-1', 'user-1', { status: 'active' });
    const b = queryKeys.projects.list('tenant-2', 'user-1', { status: 'active' });
    const c = queryKeys.projects.list('tenant-1', 'user-2', { status: 'active' });

    assert.notDeepEqual(a, b);
    assert.notDeepEqual(a, c);
  });
});

describe('context filters', () => {
  it('filters out archived zones and matches by code, Arabic, English, or path', () => {
    const zones: ZoneSummary[] = [
      {
        id: 'z1',
        projectId: 'p1',
        parentId: null,
        code: 'BLK-A',
        nameAr: 'المبنى أ',
        nameEn: 'Block A',
        zoneType: 'building',
        status: 'active',
        path: '/BLK-A',
        depth: 1,
        sortOrder: 1,
        levelNo: null,
        grossAreaM2: null,
        rowVersion: 1,
      },
      {
        id: 'z2',
        projectId: 'p1',
        parentId: 'z1',
        code: 'BLK-A-F1',
        nameAr: 'الدور الأول',
        nameEn: 'First Floor',
        zoneType: 'floor',
        status: 'archived',
        path: '/BLK-A/F1',
        depth: 2,
        sortOrder: 2,
        levelNo: 1,
        grossAreaM2: null,
        rowVersion: 1,
      },
    ];

    assert.equal(filterActiveZones(zones, '').length, 1);
    assert.equal(filterActiveZones(zones, 'المبنى').length, 1);
    assert.equal(filterActiveZones(zones, 'F1').length, 0);
  });

  it('filters work packages by selected zone and search query', () => {
    const packages: WorkPackageSummary[] = [
      {
        id: 'wp1',
        projectId: 'p1',
        tradeId: 'tr1',
        zoneId: 'z1',
        parentId: null,
        code: 'WP-01',
        nameAr: 'أعمال الخرسانة',
        nameEn: 'Concrete Works',
        status: 'active',
        progressMethod: 'quantity',
        isTimeRelated: false,
        rowVersion: 1,
      },
      {
        id: 'wp2',
        projectId: 'p1',
        tradeId: 'tr2',
        zoneId: 'z2',
        parentId: null,
        code: 'WP-02',
        nameAr: 'أعمال الكهرباء',
        nameEn: 'Electrical',
        status: 'planned',
        progressMethod: 'milestone',
        isTimeRelated: false,
        rowVersion: 1,
      },
    ];

    assert.equal(
      filterWorkPackages(packages, { query: '', zoneId: 'z1', onlySelectedZone: true }).length,
      1,
    );
    assert.equal(
      filterWorkPackages(packages, { query: 'كهرباء', zoneId: 'z1', onlySelectedZone: false }).length,
      1,
    );
  });

  it('filters active cost codes by code or name', () => {
    const codes: CostCodeSummary[] = [
      {
        id: 'cc1',
        code: '03-3000',
        parentId: null,
        level: 2,
        path: '03/03-3000',
        nameAr: 'خرسانة مسلحة',
        nameEn: 'Cast-in-Place Concrete',
        tradeId: null,
        category: 'material',
        isPostable: true,
        defaultUnitCode: 'M3',
        isActive: true,
        sortOrder: 1,
        rowVersion: 1,
      },
      {
        id: 'cc2',
        code: '99-0000',
        parentId: null,
        level: 1,
        path: '99',
        nameAr: 'مؤرشف',
        nameEn: 'Retired',
        tradeId: null,
        category: null,
        isPostable: false,
        defaultUnitCode: null,
        isActive: false,
        sortOrder: 2,
        rowVersion: 1,
      },
    ];

    assert.equal(filterCostCodes(codes, '').length, 1);
    assert.equal(filterCostCodes(codes, '03-3000').length, 1);
  });
});
