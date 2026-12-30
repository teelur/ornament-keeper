import { Affix, Button, Center, CloseButton, Container, Group, NativeSelect, Text, TextInput, Title } from "@mantine/core";
import { useDebouncedCallback, useIntersection } from "@mantine/hooks";
import { notifications } from "@mantine/notifications";
import { keepPreviousData, useInfiniteQuery, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useEffect, useRef, useState } from "react";
import { Link, useNavigate } from "react-router";
import { api, describeError, hasStatus } from "../api";
import { FilterBar } from "../components/FilterBar";
import { OrnamentGrid } from "../components/OrnamentGrid";
import { ErrorMessage, Loading } from "../components/Status";
import { endSession, ornamentsQuery, userQuery } from "../queries";
import { noFilters, sortNames, toParams, useFilters, type Filters } from "../useFilters";

export function HomePage() {
  const { data: user } = useQuery(userQuery);
  const { filters, change, isFiltered } = useFilters();
  const query = useInfiniteQuery({
    ...ornamentsQuery(toParams(filters).toString()),
    // Keeps the last results on screen while the next ones load, so the page does not flash.
    placeholderData: keepPreviousData,
  });
  const { data, error, refetch, fetchNextPage, hasNextPage, isFetching, isFetchNextPageError } = query;

  const [searchText, setSearchText] = useState(filters.search);
  const searchRef = useRef<HTMLInputElement>(null);
  const applySearch = useDebouncedCallback((search: string) => change({ search }), 250);
  const search = (text: string) => {
    setSearchText(text);
    applySearch(text);
  };
  const reset = () => {
    applySearch.cancel();
    setSearchText("");
    change(noFilters);
  };

  // Loads more a little before the end comes into view.
  const { ref: endRef, entry } = useIntersection({ rootMargin: "1000px" });
  const isNearEnd = entry?.isIntersecting ?? false;
  const pageCount = data?.pages.length; // Checks again after every page, in case the end is still in view.
  useEffect(() => {
    if (isNearEnd && hasNextPage && !isFetching && !isFetchNextPageError) fetchNextPage();
  }, [isNearEnd, pageCount, hasNextPage, isFetching, isFetchNextPageError, fetchNextPage]);

  const total = data?.pages.at(-1)!.total;
  const isEmpty = total === 0 && !isFiltered && !query.isPlaceholderData;

  return (
    <Container component="main" size="sm" pt="lg" pb={120}>
      <title>My ornaments - Ornament Keeper</title>
      <Group justify="space-between" gap={0}>
        <Title order={1}>My ornaments</Title>
        <Group gap={0} mx="-xs">
          {user?.isAdmin && (
            <Button component={Link} to="/users" variant="subtle" px="xs">
              Users
            </Button>
          )}
          <Button component={Link} to="/security" variant="subtle" px="xs">
            Security
          </Button>
          <SignOutButton />
        </Group>
      </Group>

      {isEmpty ? (
        <Text c="dimmed">Your collection is empty. Add your first ornament.</Text>
      ) : (
        <>
          <form
            role="search"
            className="search"
            onSubmit={(event) => {
              event.preventDefault();
              applySearch.flush();
              searchRef.current?.blur(); // Closes the phone's keyboard, to show the results.
            }}
          >
            <TextInput ref={searchRef} aria-label="Search" placeholder="Name, series, or item number"
              enterKeyHint="search" autoComplete="off" autoCorrect="off" maxLength={200} value={searchText}
              onChange={(event) => search(event.currentTarget.value)}
              rightSection={
                searchText && (
                  <CloseButton aria-label="Clear search" size="lg"
                    onClick={() => {
                      search("");
                      applySearch.flush();
                      searchRef.current?.focus();
                    }} />
                )
              } />
          </form>
          <FilterBar filters={filters} onChange={change} />

          <Group justify="space-between" gap="xs" mb="xs">
            <Text c="dimmed" role="status">{total !== undefined && describeTotal(total, isFiltered)}</Text>
            <NativeSelect aria-label="Sort by" variant="unstyled" className="sort" value={filters.sort}
              onChange={(event) => change({ sort: event.currentTarget.value as Filters["sort"] })}
              data={Object.entries(sortNames).map(([value, label]) => ({ value, label }))} />
          </Group>
          {isFiltered && (
            <Button variant="light" fullWidth mb="md" onClick={reset}>
              Reset filters
            </Button>
          )}
        </>
      )}

      {data && (
        <div className="results" data-old={query.isPlaceholderData || undefined}>
          <OrnamentGrid pages={data.pages} />
        </div>
      )}
      <div ref={endRef} />
      {error && (!data || isFetchNextPageError) ? (
        <ErrorMessage error={error} onRetry={() => (data ? fetchNextPage() : refetch())} />
      ) : (
        (!data || hasNextPage) && <Loading />
      )}

      <Affix withinPortal={false} position={{ bottom: 20, left: 16, right: 16 }} zIndex={100} style={{ pointerEvents: "none" }}>
        <Center>
          <Button component={Link} to="/add" size="lg" radius="xl" className="add-button"
            style={{ pointerEvents: "auto" }}>
            Add an ornament
          </Button>
        </Center>
      </Affix>
    </Container>
  );
}

function describeTotal(total: number, isFiltered: boolean) {
  if (total === 0) return "No ornaments match";
  const count = `${total.toLocaleString()} ${total === 1 ? "ornament" : "ornaments"}`;
  if (!isFiltered) return count;
  return `${count} ${total === 1 ? "matches" : "match"}`;
}

function SignOutButton() {
  const client = useQueryClient();
  const navigate = useNavigate();
  const signOut = useMutation({
    mutationFn: () =>
      api.signOut().catch((error) => {
        // Already signed out is what we wanted.
        if (!hasStatus(error, 401)) throw error;
      }),
    onSuccess: async () => {
      await navigate("/", { replace: true }); // Clears the filters for whoever signs in next.
      endSession(client);
    },
    onError: (error) => notifications.show({ color: "red", title: "Still signed in", message: describeError(error) }),
  });
  return (
    <Button variant="subtle" px="xs" style={{ flexShrink: 0 }} loading={signOut.isPending}
      onClick={() => signOut.mutate()}>
      Sign out
    </Button>
  );
}
