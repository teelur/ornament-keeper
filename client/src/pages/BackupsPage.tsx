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
    mutationFn: (request: () => Promise<void>) => request(),
    onSuccess: () => client.invalidateQueries({ queryKey: backupsQuery.queryKey }),
  });

  if (!user?.isAdmin) return <NotFoundPage />;
  if (!user.hasTwoFactor) return <NeedsTwoFactor title="Backups" />;
  // The server does one thing at a time.
  const unfinished = [data?.latest, data?.latestTest].find((run) => run && !run.finishedAt);
  const isTesting = unfinished != null && unfinished === data?.latestTest;
  return (
    <Container component="main" size="xs" py="md">
      <PageHeader title="Backups" />
      {data ? (
        <Stack>
          <Warning {...data} />
          <Card padding="md" shadow="sm">
            <Text fw={600}>Last good backup</Text>
            <Text>{data.lastSuccess ? formatDate(data.lastSuccess.finishedAt!) : "None yet"}</Text>
            {data.lastSuccess?.storedBytes != null && (
              <Text c="dimmed">{formatSize(data.lastSuccess.storedBytes)} of backup storage used</Text>
            )}
          </Card>
          <Card padding="md" shadow="sm">
            <Text fw={600}>Last restore test</Text>
            <TestResult test={data.latestTest} />
          </Card>
          {ask.isError && <ErrorMessage error={ask.error} />}
          <Text role="status">
            {unfinished &&
              (!unfinished.startedAt ? "Waiting for the server to start." : isTesting ? "Testing a restore now." : "Backing up now.")}
          </Text>
          <Button loading={ask.isPending} disabled={!!unfinished} onClick={() => ask.mutate(api.requestBackup)}>
            Back up now
          </Button>
          <Button
            variant="light"
            disabled={!!unfinished || ask.isPending || !data.lastSuccess}
            onClick={() => ask.mutate(api.requestRestoreTest)}
          >
            Test restore
          </Button>
          <Text c="dimmed" size="sm">
            A restore test loads the latest backup off to the side and checks that nothing is missing. The site is
            not changed.
          </Text>
        </Stack>
      ) : error ? (
        <ErrorMessage error={error} onRetry={refetch} />
      ) : (
        <Loading />
      )}
    </Container>
  );
}

function TestResult({ test }: { test: BackupRun | null }) {
  if (!test?.finishedAt) return <Text>{test ? "In progress" : "Not tested yet"}</Text>;
  return (
    <>
      <Text>
        {test.succeeded ? "Passed" : "Failed"}, {formatDate(test.finishedAt)}
      </Text>
      {test.succeeded && (
        <Text c="dimmed">
          Found {test.ornaments?.toLocaleString()} ornaments and {test.photos?.toLocaleString()} photos
        </Text>
      )}
    </>
  );
}

type Runs = { latest: BackupRun | null; lastSuccess: BackupRun | null; latestTest: BackupRun | null };

function Warning({ latest, lastSuccess, latestTest }: Runs) {
  const failed = latest?.succeeded === false ? latest : latestTest?.succeeded === false ? latestTest : null;
  if (failed) {
    return (
      <Alert color="red" title={`The last ${failed.isTest ? "restore test" : "backup"} failed, ${formatDate(failed.finishedAt!)}`}>
        {failed.error && (
          <Code block className="typed-text">
            {failed.error}
          </Code>
        )}
      </Alert>
    );
  }
  if ([latest, latestTest].some((run) => run && !run.startedAt && age(run.requestedAt) > pickupLimit)) {
    return (
      <Alert color="yellow" title="The server has not started">
        Check that the backup service is running on the server, and look at its logs.
      </Alert>
    );
  }
  if (lastSuccess && age(lastSuccess.finishedAt!) > successLimit) {
    return (
      <Alert color="yellow" title="Backups have stopped">
        There has been no good backup for more than a day. Check the backup service's logs on the server.
      </Alert>
    );
  }
  return null;
}
