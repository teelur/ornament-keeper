import { Container } from "@mantine/core";
import { notifications } from "@mantine/notifications";
import { useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { useParams } from "react-router";
import { hasStatus } from "../api";
import { OrnamentForm } from "../components/OrnamentForm";
import { PageHeader } from "../components/PageHeader";
import { ErrorMessage, Loading } from "../components/Status";
import { ornamentQuery } from "../queries";
import { useGoBack } from "../useGoBack";
import { NotFoundPage } from "./NotFoundPage";

export function EditPage() {
  const id = useParams().id!;
  const goBack = useGoBack(`/ornaments/${id}`);
  // Saving replaces every field, so start from the latest version and not a remembered one.
  const { data, error, isFetchedAfterMount, refetch } = useQuery({ ...ornamentQuery(id), refetchOnMount: "always" });
  // Once the form is open, a failed refresh in the background must not close it.
  const [readyId, setReadyId] = useState<string>();
  const isLatest = isFetchedAfterMount && !error;
  if (isLatest && readyId !== id) setReadyId(id);
  const isReady = isLatest || readyId === id;

  if (!isReady && hasStatus(error, 404)) return <NotFoundPage />;

  return (
    <Container component="main" size="xs" py="md">
      <PageHeader title="Edit ornament" backTo={`/ornaments/${id}`} />
      {data && isReady ? (
        <OrnamentForm
          key={id}
          ornament={data}
          onSaved={(ornament) => {
            notifications.show({ title: "Saved", message: `${ornament.name} is up to date.` });
            goBack();
          }}
        />
      ) : error ? (
        <ErrorMessage error={error} onRetry={refetch} />
      ) : (
        <Loading />
      )}
    </Container>
  );
}
