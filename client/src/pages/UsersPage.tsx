import { Badge, Button, Card, Container, Group, Modal, Stack, Text, TextInput } from "@mantine/core";
import { notifications } from "@mantine/notifications";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { Link, useNavigate } from "react-router";
import { api, ApiError, hasStatus, type Account } from "../api";
import { ConfirmDialog } from "../components/ConfirmDialog";
import { NeedsTwoFactor } from "../components/NeedsTwoFactor";
import { PageHeader } from "../components/PageHeader";
import { ErrorMessage, Loading } from "../components/Status";
import { accountsQuery, userQuery } from "../queries";
import { setPasswordPath } from "../routes";
import { NotFoundPage } from "./NotFoundPage";

type Dialog = { kind: "add" } | { kind: "link" | "remove" | "turn-off"; account: Account };

/** Where admins manage accounts. The API refuses everyone else. */
export function UsersPage() {
  const { data: user } = useQuery(userQuery);
  const { data: accounts, error, refetch } = useQuery({ ...accountsQuery, enabled: user?.isAdmin && user.hasTwoFactor });
  const [dialog, setDialog] = useState<Dialog | null>(null);
  const close = () => setDialog(null);

  if (!user?.isAdmin) return <NotFoundPage />;
  if (!user.hasTwoFactor) return <NeedsTwoFactor title="Users" />;
  return (
    <Container component="main" size="xs" py="md">
      <PageHeader title="Users" />
      <Button fullWidth mb="md" onClick={() => setDialog({ kind: "add" })}>
        Add a user
      </Button>
      <Button component={Link} to="/backups" variant="light" fullWidth mb="md">
        Backups
      </Button>
      {accounts ? (
        <Stack component="ul" p={0} m={0} style={{ listStyle: "none" }}>
          {accounts.map((account) => {
            const isMe = account.username === user.username;
            return (
              <Card component="li" key={account.id} padding="md" shadow="sm" aria-label={account.username}>
                <Text fw={600} className="typed-text">{account.username}</Text>
                <Group gap="xs">
                  <Text c="dimmed">
                    {account.ornamentCount.toLocaleString()} {account.ornamentCount === 1 ? "ornament" : "ornaments"}
                  </Text>
                  {account.isAdmin && <Badge variant="light" tt="none" size="lg">Admin</Badge>}
                  {isMe && <Badge variant="light" tt="none" size="lg">You</Badge>}
                  {!account.hasPassword && (
                    <Badge variant="outline" color="#8a4b00" tt="none" size="lg">No password yet</Badge>
                  )}
                </Group>
                <Group gap="xs" mt="sm">
                  <Button variant="light" onClick={() => setDialog({ kind: "link", account })}>
                    {isMe ? "Change password" : account.hasPassword ? "Reset password" : "New link"}
                  </Button>
                  {!isMe && account.hasTwoFactor && (
                    <Button variant="subtle" onClick={() => setDialog({ kind: "turn-off", account })}>
                      Turn off two-step sign-in
                    </Button>
                  )}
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

      {dialog?.kind === "add" && <AddDialog onClose={close} />}
      {dialog?.kind === "link" && (
        <LinkDialog account={dialog.account} isMe={dialog.account.username === user.username} onClose={close} />
      )}
      {dialog?.kind === "turn-off" && <TurnOffDialog account={dialog.account} onClose={close} />}
      {dialog?.kind === "remove" && <RemoveDialog account={dialog.account} onClose={close} />}
    </Container>
  );
}

function AddDialog({ onClose }: { onClose: () => void }) {
  const client = useQueryClient();
  const [username, setUsername] = useState("");
  const add = useMutation({
    mutationFn: (username: string) => api.addAccount(username),
    onSuccess: () => client.invalidateQueries({ queryKey: accountsQuery.queryKey }),
  });
  const fieldError = add.error instanceof ApiError ? add.error.fields.username : undefined;

  return (
    <Modal opened onClose={onClose} title={add.data ? "User added" : "Add a user"} centered
      closeOnClickOutside={!add.data} closeButtonProps={{ "aria-label": "Close" }}>
      {add.data ? (
        <ShareLink username={add.variables.trim()} token={add.data.token} onClose={onClose} />
      ) : (
        <form
          noValidate
          onSubmit={(event) => {
            event.preventDefault();
            if (!add.isPending) add.mutate(username);
          }}
        >
          <Stack>
            {add.isError && !fieldError && <ErrorMessage error={add.error} />}
            <Text>You get a link to send them, so they can choose their own password.</Text>
            <TextInput label="Username" autoComplete="off" autoCapitalize="none" autoCorrect="off" spellCheck={false}
              description="What they sign in with, such as mary.smith."
              data-autofocus value={username} error={fieldError}
              onChange={(event) => setUsername(event.currentTarget.value)} />
            <Button type="submit" loading={add.isPending}>
              Add user
            </Button>
          </Stack>
        </form>
      )}
    </Modal>
  );
}

/** Makes a link for an account that already exists. */
function LinkDialog({ account, isMe, onClose }: { account: Account; isMe: boolean; onClose: () => void }) {
  const navigate = useNavigate();
  const create = useMutation({
    mutationFn: () => api.createPasswordLink(account.id),
    onSuccess: ({ token }) => {
      if (isMe) navigate(`${setPasswordPath}#${token}`);
    },
  });
  const title = isMe ? "Change your password" : account.hasPassword ? "Reset password" : "New link";

  return (
    <Modal opened onClose={onClose} title={title} centered closeOnClickOutside={!create.data}
      closeButtonProps={{ "aria-label": "Close" }}>
      {create.data && !isMe ? (
        <ShareLink username={account.username} token={create.data.token} onClose={onClose} />
      ) : (
        <Stack>
          {create.isError && <ErrorMessage error={create.error} />}
          <Text className="typed-text">
            {isMe
              ? "Changing it signs you out on your other devices."
              : `You get a link to send to ${account.username}, so they can choose a new password. ` +
                (account.hasPassword ? "Their current password works until they do. " : "") +
                "Any earlier link stops working."}
          </Text>
          <Button loading={create.isPending} onClick={() => create.mutate()}>
            {isMe ? "Continue" : "Make a link"}
          </Button>
        </Stack>
      )}
    </Modal>
  );
}

function ShareLink({ username, token, onClose }: { username: string; token: string; onClose: () => void }) {
  const url = `${window.location.origin}${setPasswordPath}#${token}`;
  const [isCopied, setIsCopied] = useState(false);
  return (
    <Stack>
      <Text className="typed-text">
        {`Send this link to ${username} only. Whoever opens it can choose the password. It works once, for 7 days, and is not shown again.`}
      </Text>
      <TextInput label="Link" readOnly value={url} onFocus={(event) => event.currentTarget.select()} />
      {/* Browsers only offer these over HTTPS. Without them, the link can be copied from the field. */}
      {"share" in navigator && (
        <Button
          onClick={() => {
            // Closing the share sheet counts as an error, but there is nothing to tell.
            navigator.share({ title: "Ornament Keeper", text: "Choose your password for Ornament Keeper:", url }).catch(() => {});
          }}
        >
          Share link
        </Button>
      )}
      {"clipboard" in navigator && (
        <Button variant="light" onClick={() => navigator.clipboard.writeText(url).then(() => setIsCopied(true), () => {})}>
          {isCopied ? "Copied" : "Copy link"}
        </Button>
      )}
      <Button variant="subtle" onClick={onClose}>
        Done
      </Button>
    </Stack>
  );
}

function TurnOffDialog({ account, onClose }: { account: Account; onClose: () => void }) {
  const client = useQueryClient();
  const turnOff = useMutation({
    mutationFn: () => api.turnOffTwoFactor(account.id),
    onSuccess: () => {
      notifications.show({ title: "Turned off", message: `${account.username} can sign in with just their password.` });
      client.invalidateQueries({ queryKey: accountsQuery.queryKey });
      onClose();
    },
  });
  return (
    <ConfirmDialog
      opened
      title="Turn off two-step sign-in?"
      message={
        <Stack>
          {`Only do this if ${account.username} has lost their authenticator app and recovery codes, and you are sure it is them asking. They will be signed out, and can sign in with just their password.`}
          {turnOff.isError && <ErrorMessage error={turnOff.error} />}
        </Stack>
      }
      cancelLabel="Leave it on"
      confirmLabel="Turn off"
      isPending={turnOff.isPending}
      onCancel={onClose}
      onConfirm={() => turnOff.mutate()}
    />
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
      notifications.show({ title: "Removed", message: `${account.username} no longer has an account.` });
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
          {`${account.username} will not be able to sign in. ${collection} This cannot be undone.`}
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
