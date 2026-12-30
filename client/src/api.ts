export interface Series {
  id: string;
  name: string;
  ornamentCount: number;
}

export interface Ornament {
  id: string;
  name: string;
  year: number | null;
  series: { id: string; name: string } | null;
  numberInSeries: number | null;
  isSpecialEdition: boolean;
  editionName: string | null;
  itemNumber: string | null;
  /** Dollars, with up to two decimals. */
  price: number | null;
  owner: string | null;
  notes: string | null;
  photoId: string | null;
}

export interface OrnamentInput extends Omit<Ornament, "id" | "series" | "photoId"> {
  seriesId: string | null;
}

/** Someone who can sign in, as admins see them. */
export interface Account {
  id: string;
  username: string;
  isAdmin: boolean;
  /** False until they choose one through their link. */
  hasPassword: boolean;
  hasTwoFactor: boolean;
  ornamentCount: number;
}

/** One backup or restore test, waiting, running or done. */
export interface BackupRun {
  isTest: boolean;
  requestedAt: string;
  startedAt: string | null;
  finishedAt: string | null;
  succeeded: boolean | null;
  storedBytes: number | null;
  ornaments: number | null;
  photos: number | null;
  error: string | null;
}

export interface OrnamentPage {
  items: Ornament[];
  total: number;
  page: number;
  pageSize: number;
}

/** The API answered, but with an error. When it could not be reached, fetch throws a TypeError instead. */
export class ApiError extends Error {
  constructor(
    readonly status: number,
    message: string,
    /** Messages by field name, when the problem is something the person typed. */
    readonly fields: Record<string, string> = {},
  ) {
    super(message);
  }
}

/** The API refuses anything larger. */
export const maxPhotoBytes = 25 * 1024 * 1024;

export const photoUrl = (photoId: string, size: "full" | "thumbnail") => `/api/photos/${photoId}/${size}`;

async function request<T>(method: string, path: string, body?: unknown): Promise<T> {
  const response = await fetch(`/api${path}`, {
    method,
    headers: {
      // The API requires this on every change, to block requests forged by other websites.
      "X-Ornament-Keeper": "1",
      ...(body !== undefined && !(body instanceof Blob) && { "Content-Type": "application/json" }),
    },
    body: body === undefined || body instanceof Blob ? body : JSON.stringify(body),
  });

  if (!response.ok) {
    const problem = await response.json().catch(() => ({}));
    const fields = Object.entries<string[]>(problem.errors ?? {}).map(([name, messages]) => [name, messages[0]]);
    throw new ApiError(
      response.status,
      problem.detail ?? "Something went wrong. Please try again.",
      Object.fromEntries(fields),
    );
  }
  return response.status === 204 ? (undefined as T) : response.json();
}

/** There when the password was right, and a code is needed to finish signing in. */
type SignInAnswer = { needsCode: true } | undefined;

export const api = {
  signIn: (username: string, password: string) => request<SignInAnswer>("POST", "/auth/sign-in", { username, password }),
  /** A code from an authenticator app, or a recovery code. */
  sendCode: (code: string) => request<void>("POST", "/auth/sign-in/code", { code }),
  signOut: () => request<void>("POST", "/auth/sign-out"),
  /** Says whose link it is, without using it up. */
  checkPasswordLink: (token: string) => request<{ username: string }>("POST", "/auth/password-link", { token }),
  /** Uses up the link, and signs in, unless a code is needed too. */
  setPassword: (token: string, password: string) => request<SignInAnswer>("POST", "/auth/set-password", { token, password }),
  getUser: () => request<{ username: string; isAdmin: boolean; hasTwoFactor: boolean }>("GET", "/auth/me"),

  getTwoFactor: () => request<{ recoveryCodesLeft: number }>("GET", "/auth/two-factor"),
  /** Makes the secret to put in an authenticator app. */
  setUpTwoFactor: (password: string) => request<{ secret: string; uri: string }>("POST", "/auth/two-factor/setup", { password }),
  /** The recovery codes cannot be looked up again. */
  enableTwoFactor: (code: string) => request<{ codes: string[] }>("POST", "/auth/two-factor/enable", { code }),
  replaceRecoveryCodes: (password: string) => request<{ codes: string[] }>("POST", "/auth/two-factor/recovery-codes", { password }),
  disableTwoFactor: (password: string) => request<void>("POST", "/auth/two-factor/disable", { password }),

  listAccounts: () => request<Account[]>("GET", "/users"),
  /** Returns the secret for a one-time link, which cannot be looked up again. */
  addAccount: (username: string) => request<{ token: string }>("POST", "/users", { username }),
  /** Also cancels the link the account had before. */
  createPasswordLink: (id: string) => request<{ token: string }>("POST", `/users/${id}/password-link`),
  /** For someone who lost their authenticator app and recovery codes. */
  turnOffTwoFactor: (id: string) => request<void>("DELETE", `/users/${id}/two-factor`),
  removeAccount: (id: string) => request<void>("DELETE", `/users/${id}`),

  getBackups: () => request<{ latest: BackupRun | null; lastSuccess: BackupRun | null; latestTest: BackupRun | null }>("GET", "/backups"),
  requestBackup: () => request<void>("POST", "/backups"),
  requestRestoreTest: () => request<void>("POST", "/backups/test"),

  listSeries: () => request<Series[]>("GET", "/series"),
  /** Returns the existing series when there already is one with this name. */
  addSeries: (name: string) => request<Series>("POST", "/series", { name }),

  listOrnaments: (params: URLSearchParams) => request<OrnamentPage>("GET", `/ornaments?${params}`),
  listYears: () => request<number[]>("GET", "/ornaments/years"),
  listOwners: () => request<string[]>("GET", "/ornaments/owners"),
  getOrnament: (id: string) => request<Ornament>("GET", `/ornaments/${id}`),
  /** Sending the same ID again updates the ornament instead of adding another. */
  addOrnament: (id: string, input: OrnamentInput) => request<Ornament>("POST", "/ornaments", { ...input, id }),
  editOrnament: (id: string, input: OrnamentInput) => request<Ornament>("PUT", `/ornaments/${id}`, input),
  /** Replaces the photo the ornament had. */
  uploadPhoto: (id: string, photo: File) => request<Ornament>("PUT", `/ornaments/${id}/photo`, photo),
  removePhoto: (id: string) => request<void>("DELETE", `/ornaments/${id}/photo`),
  deleteOrnament: (id: string) => request<void>("DELETE", `/ornaments/${id}`),
};

/** Like crypto.randomUUID, which browsers only offer over HTTPS. */
export function createId() {
  const hex = Array.from(crypto.getRandomValues(new Uint8Array(16)), (byte) => byte.toString(16).padStart(2, "0"));
  return hex.join("").replace(/^(.{8})(.{4})(.{4})(.{4})/, "$1-$2-$3-$4-");
}

export const hasStatus = (error: unknown, status: number) => error instanceof ApiError && error.status === status;

export const describeError = (error: unknown) =>
  error instanceof ApiError
    ? error.message
    : "Could not reach Ornament Keeper. Check your connection and try again.";
