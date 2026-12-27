import { Badge, Button, Card, Container, Group, Modal, Stack, Text, TextInput } from "@mantine/core";
import { notifications } from "@mantine/notifications";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { api, ApiError, hasStatus, type Account } from "../api";
import { ConfirmDialog } from "../components/ConfirmDialog";
import { PageHeader } from "../components/PageHeader";
import { ErrorMessage, Loading } from "../components/Status";
import { accountsQuery, userQuery } from "../queries";
import { NotFoundPage } from "./NotFoundPage";

type Dialog = { kind: "add" } | { kind: "password" | "remove"; account: Account };

/** Where admins manage accounts. The API refuses everyone else. */
export function UsersPage() {
  const { data: user } = useQuery(userQuery);
  const { data: accounts, error, refetch } = useQuery({ ...accountsQuery, enabled: user?.isAdmin });
  const [dialog, setDialog] = useState<Dialog | null>(null);
  const close = () => setDialog(null);

  if (!user?.isAdmin) return <NotFoundPage />;
  return (
    <Container component="main" size="xs" py="md">
      <PageHeader title="Users" />
      <Button fullWidth mb="md" onClick={() => setDialog({ kind: "add" })}>
        Add a user
      </Button>
      {accounts ? (
        <Stack component="ul" p={0} m={0} style={{ listStyle: "none" }}>
          {accounts.map((account) => {
            const isMe = account.email === user.email;
            return (
              <Card component="li" key={account.id} padding="md" shadow="sm" aria-label={account.email}>
                <Text fw={600} className="typed-text">{account.email}</Text>
                <Group gap="xs">
                  <Text c="dimmed">
                    {account.ornamentCount.toLocaleString()} {account.ornamentCount === 1 ? "ornament" : "ornaments"}
                  </Text>
                  {account.isAdmin && <Badge variant="light" tt="none" size="lg">Admin</Badge>}
                  {isMe && <Badge variant="light" tt="none" size="lg">You</Badge>}
                </Group>
                <Group gap="xs" mt="sm">
                  <Button variant="light" onClick={() => setDialog({ kind: "password", account })}>
                    Reset password
                  </Button>
                  {!isMe && (
                    <Button variant="subtle" color="#a92b25" onClick={() => setDialog({ kind: "remove", account })}>
                      Remove
                    </Button>
                  )}
                </Group>
              </Card>
            );
          })}
        </Stack>
      ) : error ? (
        <ErrorMessage error={error} onRetry={refetch} />
      ) : (
        <Loading />
      )}

      {dialog?.kind === "add" && <AccountDialog onClose={close} />}
      {dialog?.kind === "password" && (
        <AccountDialog account={dialog.account} isMe={dialog.account.email === user.email} onClose={close} />
      )}
      {dialog?.kind === "remove" && <RemoveDialog account={dialog.account} onClose={close} />}
    </Container>
  );
}

/** Adds an account, or sets a new password for an existing one. */
function AccountDialog({ account, isMe, onClose }: { account?: Account; isMe?: boolean; onClose: () => void }) {
  const client = useQueryClient();
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");

  const save = useMutation({
    mutationFn: () => (account ? api.resetPassword(account.id, password) : api.addAccount(email, password)),
    onSuccess: () => {
      notifications.show({
        title: account ? "Password changed" : "User added",
        message: `${account?.email ?? email.trim()} can now sign in with this password.`,
      });
      client.invalidateQueries({ queryKey: accountsQuery.queryKey });
      onClose();
    },
  });
  const fields = save.error instanceof ApiError ? save.error.fields : {};
  const hasFieldErrors = Object.keys(fields).length > 0;

  return (
    <Modal opened onClose={onClose} title={account ? "Reset password" : "Add a user"} centered
      closeButtonProps={{ "aria-label": "Close" }}>
      <form
        noValidate
        autoComplete="off"
        onSubmit={(event) => {
          event.preventDefault();
          if (!save.isPending) save.mutate();
        }}
      >
        <Stack>
          {save.isError && !hasFieldErrors && <ErrorMessage error={save.error} />}
          {account ? (
            <Text className="typed-text">
              {isMe
                ? "This signs you out on every device within a minute."
                : `${account.email} will be signed out on every device within a minute.`}
            </Text>
          ) : (
            <TextInput label="Email" type="email" inputMode="email" autoComplete="off" autoCapitalize="none"
              data-autofocus value={email} error={fields.email}
              onChange={(event) => setEmail(event.currentTarget.value)} />
          )}
          {/* Not hidden, because the admin has to pass it on. */}
          <TextInput label={account ? "New password" : "Password"} autoComplete="off" autoCapitalize="none"
            autoCorrect="off" spellCheck={false} data-autofocus={account ? true : undefined}
            description="At least 12 characters. A few unrelated words work well. Note it down, because it is not shown again."
            value={password} error={fields.password}
            onChange={(event) => setPassword(event.currentTarget.value)} />
          <Button type="submit" loading={save.isPending}>
            {account ? "Change password" : "Add user"}
          </Button>
        </Stack>
      </form>
    </Modal>
  );
}

function RemoveDialog({ account, onClose }: { account: Account; onClose: () => void }) {
  const client = useQueryClient();
  const remove = useMutation({
    mutationFn: () =>
      api.removeAccount(account.id).catch((error) => {
        // Already removed, perhaps on another device.
        if (!hasStatus(error, 404)) throw error;
      }),
    onSuccess: () => {
      notifications.show({ title: "Removed", message: `${account.email} no longer has an account.` });
      client.invalidateQueries({ queryKey: accountsQuery.queryKey });
      onClose();
    },
  });
  const collection =
    account.ornamentCount === 0
      ? "Their collection is empty."
      : account.ornamentCount === 1
        ? "Their 1 ornament and its photo will be deleted too."
        : `All ${account.ornamentCount.toLocaleString()} of their ornaments and photos will be deleted too.`;
  return (
    <ConfirmDialog
      opened
      title="Remove this user?"
      message={
        <Stack>
          {`${account.email} will not be able to sign in. ${collection} This cannot be undone.`}
          {remove.isError && <ErrorMessage error={remove.error} />}
        </Stack>
      }
      cancelLabel="Keep them"
      confirmLabel="Remove"
      isPending={remove.isPending}
      onCancel={onClose}
      onConfirm={() => remove.mutate()}
    />
  );
}
