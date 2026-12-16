import { generateKeyPairSync, createPublicKey } from 'node:crypto';
import { existsSync, readFileSync, renameSync, writeFileSync } from 'node:fs';

function atomicWrite(path, content, mode) {
  writeFileSync(path + '.tmp', content, { mode });
  renameSync(path + '.tmp', path);
}

for (const name of ['access', 'monitoring']) {
  const privatePath = `/private-${name}/key.pem`;
  const publicPath = `/public-keys/${name}.pem`;
  if (!existsSync(privatePath)) {
    const { privateKey } = generateKeyPairSync('rsa', {
      modulusLength: 2048,
      privateKeyEncoding: { type: 'pkcs8', format: 'pem' },
      publicKeyEncoding: { type: 'spki', format: 'pem' }
    });
    atomicWrite(privatePath, privateKey, 0o400);
  }
  const publicKey = createPublicKey(readFileSync(privatePath)).export({ type: 'spki', format: 'pem' });
  if (!existsSync(publicPath) || readFileSync(publicPath, 'utf8') !== publicKey) {
    atomicWrite(publicPath, publicKey, 0o644);
  }
}
