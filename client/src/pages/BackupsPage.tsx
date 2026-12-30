import { Alert, Button, Card, Code, Container, Stack, Text } from "@mantine/core";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { api, type BackupRun } from "../api";
import { NeedsTwoFactor } from "../components/NeedsTwoFactor";
import { PageHeader } from "../components/PageHeader";
import { ErrorMessage, Loading } from "../components/Status";
import { backupsQuery, userQuery } from "../queries";
import { NotFoundPage } from "./NotFoundPage";

const hour = 60 * 60 * 1000;
/** The server looks every minute, so a request older than this is not being picked up. */
const pickupLimit = 3 * 60 * 1000;
/** Backups run nightly, so by now one has been missed. */
const successLimit = 36 * hour;

const formatDate = (date: string) => new Date(date).toLocaleString(undefined, { dateStyle: "medium", timeStyle: "short" });
const formatSize = (bytes: number) =>
  bytes < 1e9 ? `${Math.max(1, Math.round(bytes / 1e6)).toLocaleString()} MB` : `${(bytes / 1e9).toFixed(1)} GB`;
const age = (date: string) => Date.now() - new Date(date).getTime();

/** Where admins see whether backups work, and ask for one. The API refuses everyone else. */
export function BackupsPage() {
  const client = useQueryClient();
  const { data: user } = useQuery(userQuery);
  const { data, error, refetch } = useQuery({ ...backupsQuery, enabled: user?.isAdmin && user.hasTwoFactor });
  const ask = useMutation({
    mutationFn: api.requestBackup,
    onSuccess: () => client.invalidateQueries({ queryKey: backupsQuery.queryKey }),
  });

  if (!user?.isAdmin) return <NotFoundPage />;
  if (!user.hasTwoFactor) return <NeedsTwoFactor title="Backups" />;
  const latest = data?.latest;
  const isUnfinished = latest != null && !latest.finishedAt;
  return (
    <Container component="main" size="xs" py="md">
      <PageHeader title="Backups" />
      {data ? (
        <Stack>
          <Warning latest={data.latest} lastSuccess={data.lastSuccess} />
          <Card padding="md" shadow="sm">
            <Text fw={600}>Last good backup</Text>
            <Text>{data.lastSuccess ? formatDate(data.lastSuccess.finishedAt!) : "None yet"}</Text>
            {data.lastSuccess?.storedBytes != null && (
              <Text c="dimmed">{formatSize(data.lastSuccess.storedBytes)} of backup storage used</Text>
            )}
          </Card>
          {ask.isError && <ErrorMessage error={ask.error} />}
          <Text role="status">
            {isUnfinished &&
              (latest.startedAt ? "Backing up now. The site pauses for a moment." : "Waiting for the server to start.")}
          </Text>
          <Button loading={ask.isPending} disabled={isUnfinished} onClick={() => ask.mutate()}>
            Back up now
          </Button>
        </Stack>
      ) : error ? (
        <ErrorMessage error={error} onRetry={refetch} />
      ) : (
        <Loading />
      )}
    </Container>
  );
}

function Warning({ latest, lastSuccess }: { latest: BackupRun | null; lastSuccess: BackupRun | null }) {
  if (latest?.succeeded === false) {
    return (
      <Alert color="red" title={`The last backup failed, ${formatDate(latest.finishedAt!)}`}>
        {latest.error && (
          <Code block className="typed-text">
            {latest.error}
          </Code>
        )}
      </Alert>
    );
  }
  if (latest && !latest.startedAt && age(latest.requestedAt) > pickupLimit) {
    return (
      <Alert color="yellow" title="The server has not started the backup">
        Check that backups are scheduled on the server. The steps are in docs/LAUNCH.md.
      </Alert>
    );
  }
  if (lastSuccess && age(lastSuccess.finishedAt!) > successLimit) {
    return (
      <Alert color="yellow" title="Backups have stopped">
        There has been no good backup for more than a day. Check the schedule on the server.
      </Alert>
    );
  }
  return null;
}
