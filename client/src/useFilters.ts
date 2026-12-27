import { useSearchParams } from "react-router";

export const sortNames = {
  recentlyAdded: "Recently added",
  name: "Name, A to Z",
  yearNewest: "Newest year first",
  yearOldest: "Oldest year first",
};

const isSort = (value: string | null): value is keyof typeof sortNames => value !== null && value in sortNames;

export interface Filters {
  search: string;
  year: string;
  seriesId: string;
  oneOffsOnly: boolean;
  specialEditionsOnly: boolean;
  sort: keyof typeof sortNames;
}

export const noFilters = { search: "", year: "", seriesId: "", oneOffsOnly: false, specialEditionsOnly: false };

/** Keeps the filters in the address, so they are still there after opening an ornament and coming back. */
export function useFilters() {
  const [params, setParams] = useSearchParams();
  const sort = params.get("sort");
  const filters: Filters = {
    search: params.get("search") ?? "",
    year: params.get("year") ?? "",
    seriesId: params.get("seriesId") ?? "",
    oneOffsOnly: params.has("oneOffsOnly"),
    specialEditionsOnly: params.has("specialEditionsOnly"),
    sort: isSort(sort) ? sort : "recentlyAdded",
  };

  const change = (changes: Partial<Filters>) => setParams(toParams({ ...filters, ...changes }), { replace: true });

  return { filters, change, isFiltered: toParams(filters).size > (filters.sort === "recentlyAdded" ? 0 : 1) };
}

/** Leaves out everything that is not in use. The API understands the same names. */
export function toParams({ search, sort, ...rest }: Filters) {
  const values = { search: search.trim(), sort: sort === "recentlyAdded" ? "" : sort, ...rest };
  return new URLSearchParams(
    Object.entries(values)
      .filter(([, value]) => value)
      .map(([name, value]) => [name, String(value)]),
  );
}
