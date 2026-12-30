import { infiniteQueryOptions, MutationCache, QueryCache, QueryClient, queryOptions } from "@tanstack/react-query";
import { api, ApiError, hasStatus } from "./api";

export interface User {
  username: string;
  isAdmin: boolean;
  hasTwoFactor: boolean;
  /** The session ended while the app was open. The current screen stays, so nothing typed is lost. */
  expired: boolean;
}

export const userQuery = queryOptions({
  queryKey: ["user"],
  queryFn: async (): Promise<User | null> => {
    try {
      return { ...(await api.getUser()), expired: false };
    } catch (error) {
      if (hasStatus(error, 401)) return null;
      throw error;
    }
  },
  staleTime: Infinity,
});

export const twoFactorQuery = queryOptions({ queryKey: ["two-factor"], queryFn: api.getTwoFactor });

export const accountsQuery = queryOptions({ queryKey: ["accounts"], queryFn: api.listAccounts });

export const backupsQuery = queryOptions({
  queryKey: ["backups"],
  queryFn: api.getBackups,
  // Follows a backup or restore test that is waiting or running.
  refetchInterval: ({ state }) =>
    [state.data?.latest, state.data?.latestTest].some((run) => run && !run.finishedAt) ? 5000 : false,
});

export const seriesQuery = queryOptions({ queryKey: ["series"], queryFn: api.listSeries });

export const yearsQuery = queryOptions({ queryKey: ["ornaments", "years"], queryFn: api.listYears });

export const ownersQuery = queryOptions({ queryKey: ["ornaments", "owners"], queryFn: api.listOwners });

/** Ornaments that match the filters, loaded a page at a time. */
export const ornamentsQuery = (filters: string) =>
  infiniteQueryOptions({
    queryKey: ["ornaments", "list", filters],
    queryFn: ({ pageParam }) => {
      const params = new URLSearchParams(filters);
      if (!params.has("sort")) params.set("sort", "recentlyAdded");
      params.set("page", String(pageParam));
      params.set("pageSize", "96"); // Fills whole rows of two or three.
      return api.listOrnaments(params);
    },
    initialPageParam: 1,
    getNextPageParam: ({ page, pageSize, total }) => (page * pageSize < total ? page + 1 : undefined),
  });

export const ornamentQuery = (id: string) =>
  queryOptions({ queryKey: ["ornament", id], queryFn: () => api.getOrnament(id) });

export function createQueryClient() {
  const onError = (error: unknown) => {
    if (hasStatus(error, 401)) {
      client.setQueryData(userQuery.queryKey, (user) => user && { ...user, expired: true });
    }
  };
  const client: QueryClient = new QueryClient({
    queryCache: new QueryCache({ onError }),
    mutationCache: new MutationCache({ onError }),
    defaultOptions: {
      queries: {
        // Trying again only helps when the connection or the server had a problem.
        retry: (count, error) => count < 2 && !(error instanceof ApiError && error.status < 500),
      },
    },
  });
  return client;
}

/** Tells the other tabs when someone signs in or out here, because all tabs share one session. */
const sessionChannel = new BroadcastChannel("session");
type SessionChange = "signed in" | "signed out";
const announce = (change: SessionChange) => sessionChannel.postMessage(change);

/** Keeps this tab on the same person as the others. Returns a function that stops it. */
export function followSession(client: QueryClient) {
  async function check() {
    const shown = client.getQueryData(userQuery.queryKey);
    if (shown === undefined) return; // Still loading.
    try {
      const user = await api.getUser();
      if (client.getQueryData(userQuery.queryKey) !== shown) return; // Changed here in the meantime.
      if (user.username !== shown?.username || shown.expired) showUser(client, user);
    } catch (error) {
      if (hasStatus(error, 401)) {
        client.setQueryData(userQuery.queryKey, (current) => current && { ...current, expired: true });
      }
    }
  }
  const onMessage = ({ data }: MessageEvent<SessionChange>) => {
    if (data === "signed out") showSignedOut(client);
    else check();
  };
  // A phone may have paused this tab when the message was sent.
  const onVisible = () => document.visibilityState === "visible" && check();
  sessionChannel.addEventListener("message", onMessage);
  document.addEventListener("visibilitychange", onVisible);
  return () => {
    sessionChannel.removeEventListener("message", onMessage);
    document.removeEventListener("visibilitychange", onVisible);
  };
}

/** Loads who just signed in, and forgets the last person's collection if that was someone else. */
export async function startSession(client: QueryClient) {
  const user = await api.getUser();
  announce("signed in");
  await showUser(client, user);
}

export function endSession(client: QueryClient) {
  announce("signed out");
  showSignedOut(client);
}

function showSignedOut(client: QueryClient) {
  client.setQueryData(userQuery.queryKey, null);
  forgetCollection(client);
}

async function showUser(client: QueryClient, user: Omit<User, "expired">) {
  const previousUser = client.getQueryData(userQuery.queryKey);
  if (user.username !== previousUser?.username) forgetCollection(client);
  client.setQueryData(userQuery.queryKey, { ...user, expired: false });
  await client.invalidateQueries({ predicate: (query) => query.queryKey[0] !== userQuery.queryKey[0] });
}

/** Forgets everything loaded for one person, before someone else uses the app. */
function forgetCollection(client: QueryClient) {
  client.removeQueries({ predicate: (query) => query.queryKey[0] !== userQuery.queryKey[0] });
}
