import { infiniteQueryOptions, MutationCache, QueryCache, QueryClient, queryOptions } from "@tanstack/react-query";
import { api, ApiError, hasStatus } from "./api";

export interface User {
  username: string;
  isAdmin: boolean;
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

export const accountsQuery = queryOptions({ queryKey: ["accounts"], queryFn: api.listAccounts });

export const seriesQuery = queryOptions({ queryKey: ["series"], queryFn: api.listSeries });

export const yearsQuery = queryOptions({ queryKey: ["ornaments", "years"], queryFn: api.listYears });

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

/** Loads who just signed in, and forgets the last person's collection if that was someone else. */
export async function startSession(client: QueryClient) {
  const previousUser = client.getQueryData(userQuery.queryKey);
  const user = await api.getUser();
  if (user.username !== previousUser?.username) forgetCollection(client);
  client.setQueryData(userQuery.queryKey, { ...user, expired: false });
  await client.invalidateQueries({ predicate: (query) => query.queryKey[0] !== userQuery.queryKey[0] });
}

/** Forgets everything loaded for one person, before someone else uses the app. */
export function forgetCollection(client: QueryClient) {
  client.removeQueries({ predicate: (query) => query.queryKey[0] !== userQuery.queryKey[0] });
}
