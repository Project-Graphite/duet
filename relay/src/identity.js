import { createHash, createPublicKey, randomBytes, verify } from 'node:crypto';

const P1363_BYTES = 64;

export const secret = bytes => randomBytes(bytes).toString('base64url');

export const fingerprint = data => createHash('sha256').update(data).digest('hex');

export function readKey(encoded) {
  if (typeof encoded !== 'string' || encoded.length > 200) return null;
  const der = Buffer.from(encoded, 'base64');
  try {
    const key = createPublicKey({ key: der, format: 'der', type: 'spki' });
    return key.asymmetricKeyDetails?.namedCurve === 'prime256v1' ? { id: fingerprint(der), der } : null;
  } catch {
    return null;
  }
}

export function proves(der, signature, host, nonce, purpose, subject) {
  if (typeof signature !== 'string' || signature.length > 200) return false;
  const signed = Buffer.from(signature, 'base64');
  return verify(
    'sha256',
    Buffer.from(['duet-relay-1', host, nonce, purpose, subject].join('\n')),
    { key: Buffer.from(der), format: 'der', type: 'spki', dsaEncoding: signed.length === P1363_BYTES ? 'ieee-p1363' : 'der' },
    signed,
  );
}
