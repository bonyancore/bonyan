import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { describe, it } from 'node:test';

const repoRoot = join(process.cwd(), '..', '..');

const BACKEND_SOURCES = {
  userProfile: 'backend/src/Modules/Platform/Platform.Contracts/Identity/UserProfileResponse.cs',
  siteRequests: 'backend/src/Modules/Planning/Planning.Contracts/Dtos/SiteRequests.cs',
  workPackages: 'backend/src/Modules/Core/Core.Contracts/Dtos/WorkPackages.cs',
  projects: 'backend/src/Modules/Core/Core.Contracts/Dtos/Projects.cs',
  zones: 'backend/src/Modules/Core/Core.Contracts/Dtos/Zones.cs',
  units: 'backend/src/Modules/Core/Core.Contracts/Dtos/Units.cs',
  costCodes: 'backend/src/Modules/Core/Core.Contracts/Dtos/CostCodes.cs',
};

function readSource(key: keyof typeof BACKEND_SOURCES): string {
  return readFileSync(join(repoRoot, BACKEND_SOURCES[key]), 'utf8');
}

function recordProperties(source: string, recordName: string): string[] {
  const pattern = new RegExp(`record\\s+${recordName}\\s*\\(([\\s\\S]*?)\\)\\s*;`);
  const match = source.match(pattern);
  assert.ok(match, `Backend record ${recordName} not found`);

  const body = match[1];
  const parameters: string[] = [];
  let depth = 0;
  let current = '';

  for (const char of body) {
    if (char === '<' || char === '(') depth += 1;
    if (char === '>' || char === ')') depth -= 1;
    if (char === ',' && depth === 0) {
      parameters.push(current);
      current = '';
      continue;
    }
    current += char;
  }
  if (current.trim()) parameters.push(current);

  return parameters
    .map((parameter) => parameter.replace(/\[[^\]]*\]/g, '').trim())
    .filter(Boolean)
    .map((parameter) => {
      const withoutDefault = parameter.split('=')[0].trim();
      const parts = withoutDefault.split(/\s+/);
      return parts[parts.length - 1].replace(/\?$/, '');
    });
}

function camelCase(name: string): string {
  return name.charAt(0).toLowerCase() + name.slice(1);
}

function appContracts(): string {
  return readFileSync(join(process.cwd(), 'src/core/api/contracts.ts'), 'utf8');
}

function assertFieldsPresent(appSource: string, fields: string[], recordName: string) {
  for (const field of fields) {
    assert.ok(
      appSource.includes(`${field}:`) || appSource.includes(`${field}?:`),
      `contracts.ts is missing ${recordName}.${field}`,
    );
  }
}

describe('backend contract alignment', () => {
  it('keeps every UserProfileResponse field the app reads', () => {
    const fields = recordProperties(readSource('userProfile'), 'UserProfileResponse').map(camelCase);
    assertFieldsPresent(appContracts(), fields, 'UserProfileResponse');
  });

  it('keeps every ProjectSummary field the app reads', () => {
    const fields = recordProperties(readSource('projects'), 'ProjectSummary').map(camelCase);
    assertFieldsPresent(appContracts(), fields, 'ProjectSummary');
  });

  it('keeps every WorkPackageSummary field the app reads', () => {
    const fields = recordProperties(readSource('workPackages'), 'WorkPackageSummary').map(camelCase);
    assertFieldsPresent(appContracts(), fields, 'WorkPackageSummary');
  });

  it('keeps every ZoneSummary field the app reads', () => {
    const fields = recordProperties(readSource('zones'), 'ZoneSummary').map(camelCase);
    assertFieldsPresent(appContracts(), fields, 'ZoneSummary');
  });

  it('keeps every UnitSummary field the app reads', () => {
    const fields = recordProperties(readSource('units'), 'UnitSummary').map(camelCase);
    assertFieldsPresent(appContracts(), fields, 'UnitSummary');
  });

  it('keeps every CostCodeSummary field the app reads', () => {
    const fields = recordProperties(readSource('costCodes'), 'CostCodeSummary').map(camelCase);
    assertFieldsPresent(appContracts(), fields, 'CostCodeSummary');
  });
});

describe('site request contract readiness', () => {
  const siteRequestSource = readSource('siteRequests');

  it('exposes the create input the Phase 2 form will post', () => {
    const fields = recordProperties(siteRequestSource, 'CreateSiteRequestInput').map(camelCase);
    assert.deepEqual(fields, [
      'projectId',
      'workPackageId',
      'activityId',
      'zoneId',
      'clientRequestId',
      'neededByDate',
      'requestType',
      'priority',
      'currency',
      'lines',
      'notes',
    ]);
  });

  it('keeps the optional unit price and required cost code on every line', () => {
    const fields = recordProperties(siteRequestSource, 'SiteRequestLineInput').map(camelCase);
    assert.ok(fields.includes('estimatedUnitPrice'));
    assert.ok(fields.includes('costCodeId'));
  });

  it('still lacks purchase request and received quantity fields', () => {
    const fields = recordProperties(siteRequestSource, 'SiteRequestDto').map(camelCase);
    assert.equal(fields.includes('purchaseRequestId'), false);
    assert.equal(fields.includes('quantityReceived'), false);
  });
});
