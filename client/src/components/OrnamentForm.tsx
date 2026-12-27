import { Autocomplete, Button, Stack, Switch, Textarea, TextInput } from "@mantine/core";
import { useForm } from "@mantine/form";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useEffect, useRef } from "react";
import { useBlocker } from "react-router";
import { api, ApiError, type Ornament, type OrnamentInput } from "../api";
import { ornamentQuery, seriesQuery } from "../queries";
import { ConfirmDialog } from "./ConfirmDialog";
import { ErrorMessage } from "./Status";

// Field names match the API, so its error messages land on the right field.
const toValues = (ornament?: Ornament) => ({
  name: ornament?.name ?? "",
  year: ornament?.year?.toString() ?? "",
  series: ornament?.series?.name ?? "",
  numberInSeries: ornament?.numberInSeries?.toString() ?? "",
  isSpecialEdition: ornament?.isSpecialEdition ?? false,
  editionName: ornament?.editionName ?? "",
  itemNumber: ornament?.itemNumber ?? "",
  notes: ornament?.notes ?? "",
});

type Values = ReturnType<typeof toValues>;

const isSameName = (a: string, b: string) => a.trim().toLowerCase() === b.trim().toLowerCase();

async function save(values: Values, id?: string) {
  const seriesName = values.series.trim();
  let seriesId: string | null = null;
  if (seriesName) {
    try {
      seriesId = (await api.addSeries(seriesName)).id;
    } catch (error) {
      // A series only has a name, so any problem with it belongs to the series field.
      if (error instanceof ApiError && error.fields.name) {
        throw new ApiError(error.status, error.message, { series: error.fields.name });
      }
      throw error;
    }
  }

  // Leaves out whatever is hidden, such as an edition name typed before turning the switch off.
  const isSpecialEdition = seriesId !== null && values.isSpecialEdition;
  const input: OrnamentInput = {
    name: values.name,
    year: values.year.trim() ? Number(values.year) : null,
    seriesId,
    numberInSeries: seriesId && values.numberInSeries.trim() ? Number(values.numberInSeries) : null,
    isSpecialEdition,
    editionName: isSpecialEdition ? values.editionName : null,
    itemNumber: values.itemNumber,
    notes: values.notes,
  };
  return id ? api.editOrnament(id, input) : api.addOrnament(input);
}

interface Props {
  /** The ornament to edit. Leave out to add a new one. */
  ornament?: Ornament;
  onSaved: (ornament: Ornament, addAnother: boolean) => void;
}

export function OrnamentForm({ ornament, onSaved }: Props) {
  const client = useQueryClient();
  const { data: allSeries = [] } = useQuery(seriesQuery);
  const isDone = useRef(false);

  const form = useForm<Values>({
    initialValues: toValues(ornament),
    validate: {
      name: (value) => (value.trim() ? null : "Enter a name."),
      year: (value) => (/^([1-9]\d{3})?$/.test(value.trim()) ? null : "Enter a four-digit year."),
      numberInSeries: (value, values) =>
        !values.series.trim() || /^([1-9]\d{0,8})?$/.test(value.trim()) ? null : "Enter a number of 1 or more.",
    },
  });
  const { series, isSpecialEdition } = form.values;
  const hasSeries = series.trim() !== "";
  const isNewSeries = hasSeries && !allSeries.some((known) => isSameName(known.name, series));

  const focusField = (name: string) => form.getInputNode(name)?.focus();

  const mutation = useMutation({
    mutationFn: ({ values }: { values: Values; addAnother: boolean }) => save(values, ornament?.id),
    onSuccess: (saved, { addAnother }) => {
      client.setQueryData(ornamentQuery(saved.id).queryKey, saved);
      client.invalidateQueries({ queryKey: ["ornaments"] });
      client.invalidateQueries({ queryKey: seriesQuery.queryKey });
      if (addAnother) {
        form.reset();
        window.scrollTo({ top: 0 });
      } else {
        isDone.current = true;
      }
      onSaved(saved, addAnother);
    },
    onError: (error) => {
      if (!(error instanceof ApiError)) return;
      form.setErrors(error.fields);
      const [firstField] = Object.keys(error.fields);
      if (firstField) focusField(firstField);
    },
  });
  const isFieldError = mutation.error instanceof ApiError && Object.keys(mutation.error.fields).length > 0;

  // The message is below the fields, where the keyboard may cover it. Focusing it closes the keyboard.
  const errorRef = useRef<HTMLDivElement>(null);
  useEffect(() => {
    if (mutation.error) errorRef.current?.focus();
  }, [mutation.error]);

  function submit(addAnother: boolean) {
    if (mutation.isPending) return;
    form.onSubmit(
      (values) => {
        // iPhones only open the keyboard during a tap, so this cannot wait until the save finishes.
        if (addAnother) focusField("name");
        mutation.mutate({ values, addAnother });
      },
      (errors) => focusField(Object.keys(errors)[0]!),
    )();
  }

  // Ask before losing what was typed, both inside the app and when closing the page.
  const hasUnsavedChanges = form.isDirty();
  const blocker = useBlocker(() => hasUnsavedChanges && !isDone.current);
  useEffect(() => {
    if (!hasUnsavedChanges) return;
    const warn = (event: BeforeUnloadEvent) => event.preventDefault();
    window.addEventListener("beforeunload", warn);
    return () => window.removeEventListener("beforeunload", warn);
  }, [hasUnsavedChanges]);

  return (
    <form
      noValidate
      onSubmit={(event) => {
        event.preventDefault();
        submit(false);
      }}
    >
      <Stack>
        <TextInput label="Name" required maxLength={200} autoComplete="off" {...form.getInputProps("name")} />
        <TextInput label="Year" inputMode="numeric" autoComplete="off" {...form.getInputProps("year")} />
        <Autocomplete label="Series" maxLength={200} autoComplete="off"
          description={isNewSeries ? `“${series.trim()}” will be a new series.` : "Leave empty for a one-off."}
          data={allSeries.filter((known) => known.ornamentCount > 0).map((known) => known.name)}
          {...form.getInputProps("series")} />
        {hasSeries && (
          <>
            <TextInput label="Number in series" inputMode="numeric" autoComplete="off"
              {...form.getInputProps("numberInSeries")} />
            <Switch label="Special edition" {...form.getInputProps("isSpecialEdition", { type: "checkbox" })} />
          </>
        )}
        {hasSeries && isSpecialEdition && (
          <TextInput label="Edition name" placeholder="Such as Repaint" maxLength={100} autoComplete="off"
            {...form.getInputProps("editionName")} />
        )}
        <TextInput label="Item number" description="Hallmark’s code, often on the box." maxLength={50}
          autoComplete="off" autoCapitalize="characters" {...form.getInputProps("itemNumber")} />
        <Textarea label="Notes" rows={3} maxLength={4000} {...form.getInputProps("notes")} />

        {mutation.isError && !isFieldError && (
          <div ref={errorRef} tabIndex={-1} style={{ outline: "none" }}>
            <ErrorMessage error={mutation.error} />
          </div>
        )}
        <Button type="submit" loading={mutation.isPending}>
          Save
        </Button>
        {!ornament && (
          <Button variant="light" disabled={mutation.isPending} onClick={() => submit(true)}>
            Save and add another
          </Button>
        )}
      </Stack>

      <ConfirmDialog
        opened={blocker.state === "blocked"}
        title="Leave without saving?"
        message="What you typed on this screen will be lost."
        cancelLabel="Keep editing"
        confirmLabel="Leave without saving"
        onCancel={() => blocker.reset?.()}
        onConfirm={() => blocker.proceed?.()}
      />
    </form>
  );
}
