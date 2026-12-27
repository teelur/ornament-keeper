import { Badge, Button, Card, Container, Stack, Text } from "@mantine/core";
import { notifications } from "@mantine/notifications";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { Link, useParams } from "react-router";
import { api, hasStatus, type Ornament } from "../api";
import { ConfirmDialog } from "../components/ConfirmDialog";
import { PageHeader } from "../components/PageHeader";
import { Photo } from "../components/Photo";
import { ErrorMessage, Loading } from "../components/Status";
import { editionLabel } from "../describeOrnament";
import { ornamentQuery, seriesQuery } from "../queries";
import { useGoBack } from "../useGoBack";
import { NotFoundPage } from "./NotFoundPage";

export function OrnamentPage() {
  const id = useParams().id!;
  const { data, error, refetch } = useQuery(ornamentQuery(id));

  if (hasStatus(error, 404)) return <NotFoundPage />;
  return (
    <Container component="main" size="xs" py="md">
      {data ? <Details ornament={data} /> : error ? <ErrorMessage error={error} onRetry={refetch} /> : <Loading />}
    </Container>
  );
}

function Details({ ornament }: { ornament: Ornament }) {
  const client = useQueryClient();
  const goBack = useGoBack("/");
  const [isConfirming, setIsConfirming] = useState(false);

  const remove = useMutation({
    mutationFn: () =>
      api.deleteOrnament(ornament.id).catch((error) => {
        // Already deleted, perhaps on another device.
        if (!hasStatus(error, 404)) throw error;
      }),
    onSuccess: () => {
      notifications.show({ title: "Deleted", message: `${ornament.name} is no longer in your collection.` });
      goBack();
      client.invalidateQueries({ queryKey: ["ornaments"] });
      client.invalidateQueries({ queryKey: seriesQuery.queryKey });
    },
  });

  const facts = [
    ["Year", ornament.year],
    ["Series", ornament.series?.name ?? "One-off"],
    ["Number in series", ornament.numberInSeries],
    ["Item number", ornament.itemNumber],
    ["Price", ornament.price === null ? null : `$${ornament.price.toFixed(2)}`],
    ["Owner", ornament.owner],
    ["Notes", ornament.notes],
  ].filter(([, value]) => value !== null);

  return (
    <>
      <PageHeader title={ornament.name} />
      <Card padding="lg" shadow="sm">
        <Card.Section className="page-photo">
          <Photo ornament={ornament} size="full" />
        </Card.Section>
        <Stack component="dl" gap="sm" mt="lg" mb={0}>
          {ornament.isSpecialEdition && (
            <div>
              <Text component="dt" size="sm" c="dimmed">Edition</Text>
              <dd style={{ margin: 0 }}>
                <Badge variant="light" tt="none" size="lg">{editionLabel(ornament)}</Badge>
              </dd>
            </div>
          )}
          {facts.map(([label, value]) => (
            <div key={label}>
              <Text component="dt" size="sm" c="dimmed">{label}</Text>
              <Text component="dd" m={0} className="typed-text">{value}</Text>
            </div>
          ))}
        </Stack>
      </Card>

      <Stack mt="lg">
        <Button component={Link} to={`/ornaments/${ornament.id}/edit`}>
          Edit
        </Button>
        <Button variant="subtle" color="#a92b25" onClick={() => setIsConfirming(true)}>
          Delete
        </Button>
      </Stack>

      <ConfirmDialog
        opened={isConfirming}
        title="Delete this ornament?"
        message={
          <Stack>
            {`${ornament.name} will be removed from your collection. This cannot be undone.`}
            {remove.isError && <ErrorMessage error={remove.error} />}
          </Stack>
        }
        cancelLabel="Keep it"
        confirmLabel="Delete"
        isPending={remove.isPending}
        onCancel={() => setIsConfirming(false)}
        onConfirm={() => remove.mutate()}
      />
    </>
  );
}
