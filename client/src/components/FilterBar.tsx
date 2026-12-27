import { Chip, NativeSelect } from "@mantine/core";
import { useQuery } from "@tanstack/react-query";
import { seriesQuery, yearsQuery } from "../queries";
import type { Filters } from "../useFilters";

/** A row of filters that scrolls sideways. One-offs have no series or special editions, so those switch each other off. */
export function FilterBar({ filters, onChange }: { filters: Filters; onChange: (changes: Partial<Filters>) => void }) {
  const { data: years = [] } = useQuery(yearsQuery);
  const { data: allSeries = [] } = useQuery(seriesQuery);
  const { year, seriesId, oneOffsOnly, specialEditionsOnly } = filters;

  // The chosen one stays listed even after its last ornament is gone, so the filter never looks unused.
  const yearOptions = years.map(String);
  if (year && !yearOptions.includes(year)) yearOptions.unshift(year);
  const seriesOptions = allSeries
    .filter((series) => series.ornamentCount > 0 || series.id === seriesId)
    .map((series) => ({ value: series.id, label: series.name }));
  if (seriesId && !seriesOptions.some((option) => option.value === seriesId)) {
    seriesOptions.unshift({ value: seriesId, label: "Chosen series" });
  }

  return (
    <div className="filter-bar" role="group" aria-label="Filters">
      <NativeSelect aria-label="Year" className="filter-select" data-active={year !== "" || undefined}
        value={year} onChange={(event) => onChange({ year: event.currentTarget.value })}
        data={[{ value: "", label: "Any year" }, ...yearOptions]} />
      <NativeSelect aria-label="Series" className="filter-select" data-active={seriesId !== "" || undefined}
        value={seriesId}
        onChange={({ currentTarget: { value } }) => onChange({ seriesId: value, ...(value && { oneOffsOnly: false }) })}
        data={[{ value: "", label: "Any series" }, ...seriesOptions]} />
      <Chip checked={specialEditionsOnly}
        onChange={(checked) => onChange({ specialEditionsOnly: checked, ...(checked && { oneOffsOnly: false }) })}>
        Special editions
      </Chip>
      <Chip checked={oneOffsOnly}
        onChange={(checked) =>
          onChange({ oneOffsOnly: checked, ...(checked && { seriesId: "", specialEditionsOnly: false }) })
        }>
        One-offs
      </Chip>
    </div>
  );
}
