import * as Crypto from 'expo-crypto';

export type DraftIds = {
  clientRequestId: string;
  idempotencyKey: string;
};

export function newDraftIds(): DraftIds {
  return {
    clientRequestId: Crypto.randomUUID(),
    idempotencyKey: Crypto.randomUUID(),
  };
}
