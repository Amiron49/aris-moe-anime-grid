import { AccountDto, SignInResultDto } from '../api/models';

/**
 * Passkey ceremonies. The server sends WebAuthn options as JSON and expects the credential back as JSON; these
 * endpoints are called with fetch because their bodies are WebAuthn's own JSON formats.
 */

export function passkeysSupported(): boolean {
  return typeof globalThis.PublicKeyCredential === 'function' && !!globalThis.navigator?.credentials;
}

/** Creates a passkey: for a new account (needs a display name) or as an extra passkey of the signed-in account. */
export async function createPasskey(displayName?: string): Promise<AccountDto> {
  const options = await post<CreationOptionsJson>('/auth/passkey/creation-options', { displayName: displayName ?? null });
  const credential = await ceremony(() =>
    navigator.credentials.create({ publicKey: toCreationOptions(options) }),
  );
  return post<AccountDto>('/auth/passkey/register', {
    credential: JSON.stringify(credentialToJson(credential)),
    displayName: displayName ?? null,
  });
}

/** Signs in with any passkey of this site the device has. */
export async function signInWithPasskey(): Promise<SignInResultDto> {
  const options = await post<RequestOptionsJson>('/auth/passkey/request-options', {});
  const credential = await ceremony(() => navigator.credentials.get({ publicKey: toRequestOptions(options) }));
  return post<SignInResultDto>('/auth/passkey/login', { credential: JSON.stringify(credentialToJson(credential)) });
}

/** An error with a message meant for the player. */
export class PasskeyError extends Error {}

async function ceremony(run: () => Promise<Credential | null>): Promise<PublicKeyCredential> {
  try {
    const credential = await run();
    if (!credential) throw new PasskeyError('No passkey was chosen.');
    return credential as PublicKeyCredential;
  } catch (e) {
    if (e instanceof PasskeyError) throw e;
    const name = (e as DOMException)?.name;
    if (name === 'NotAllowedError' || name === 'AbortError') throw new PasskeyError('Cancelled.');
    if (name === 'InvalidStateError') throw new PasskeyError('This device already has a passkey for your account.');
    throw new PasskeyError('Your browser could not use a passkey here.');
  }
}

async function post<T>(url: string, body: unknown): Promise<T> {
  let response: Response;
  try {
    response = await fetch(url, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify(body),
      credentials: 'same-origin',
    });
  } catch {
    throw new PasskeyError('Could not reach the server.');
  }

  if (!response.ok) {
    const problem = (await response.json().catch(() => null)) as { detail?: string; title?: string } | null;
    throw new PasskeyError(problem?.detail ?? problem?.title ?? `The server answered with ${response.status}.`);
  }
  return (await response.json()) as T;
}

// ---------------------------------------------------------------- JSON <-> WebAuthn

interface CredentialDescriptorJson {
  id: string;
  type: PublicKeyCredentialType;
  transports?: AuthenticatorTransport[];
}

interface CreationOptionsJson extends Omit<PublicKeyCredentialCreationOptions, 'challenge' | 'user' | 'excludeCredentials'> {
  challenge: string;
  user: { id: string; name: string; displayName: string };
  excludeCredentials?: CredentialDescriptorJson[];
}

interface RequestOptionsJson extends Omit<PublicKeyCredentialRequestOptions, 'challenge' | 'allowCredentials'> {
  challenge: string;
  allowCredentials?: CredentialDescriptorJson[];
}

function toCreationOptions(json: CreationOptionsJson): PublicKeyCredentialCreationOptions {
  return {
    ...json,
    challenge: fromBase64Url(json.challenge),
    user: { ...json.user, id: fromBase64Url(json.user.id) },
    excludeCredentials: json.excludeCredentials?.map(toDescriptor),
  };
}

function toRequestOptions(json: RequestOptionsJson): PublicKeyCredentialRequestOptions {
  return {
    ...json,
    challenge: fromBase64Url(json.challenge),
    allowCredentials: json.allowCredentials?.map(toDescriptor),
  };
}

function toDescriptor(d: CredentialDescriptorJson): PublicKeyCredentialDescriptor {
  return { ...d, id: fromBase64Url(d.id) };
}

export function credentialToJson(credential: PublicKeyCredential): unknown {
  const response = credential.response as AuthenticatorAttestationResponse & AuthenticatorAssertionResponse;
  const json: Record<string, unknown> = {
    id: credential.id,
    rawId: toBase64Url(credential.rawId),
    type: credential.type,
    authenticatorAttachment: credential.authenticatorAttachment ?? undefined,
    clientExtensionResults: credential.getClientExtensionResults(),
  };

  if ('attestationObject' in response && response.attestationObject) {
    json['response'] = {
      clientDataJSON: toBase64Url(response.clientDataJSON),
      attestationObject: toBase64Url(response.attestationObject),
      transports: response.getTransports?.() ?? [],
    };
  } else {
    json['response'] = {
      clientDataJSON: toBase64Url(response.clientDataJSON),
      authenticatorData: toBase64Url(response.authenticatorData),
      signature: toBase64Url(response.signature),
      userHandle: response.userHandle ? toBase64Url(response.userHandle) : null,
    };
  }
  return json;
}

export function toBase64Url(buffer: ArrayBuffer): string {
  let binary = '';
  for (const byte of new Uint8Array(buffer)) binary += String.fromCharCode(byte);
  return btoa(binary).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '');
}

export function fromBase64Url(value: string): ArrayBuffer {
  const base64 = value.replace(/-/g, '+').replace(/_/g, '/').padEnd(Math.ceil(value.length / 4) * 4, '=');
  const binary = atob(base64);
  const bytes = new Uint8Array(binary.length);
  for (let i = 0; i < binary.length; i++) bytes[i] = binary.charCodeAt(i);
  return bytes.buffer;
}
