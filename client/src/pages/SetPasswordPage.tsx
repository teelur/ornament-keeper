import { Button, Card, Container, PasswordInput, Stack, Text, TextInput, Title } from "@mantine/core";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { api, ApiError, hasStatus } from "../api";
import { CodeForm } from "../components/CodeForm";
import { ErrorMessage, Loading } from "../components/Status";
import { startSession } from "../queries";

/** Where a one-time link leads. Works signed out, and also when someone else is signed in. */
export function SetPasswordPage({ token, onDone }: { token: string; onDone: () => void }) {
  const link = useQuery({
    queryKey: ["password-link", token],
    queryFn: () => api.checkPasswordLink(token),
    staleTime: Infinity, // Checking again after using it would only say that it is used.
  });

  return (
    <Container component="main" size="xs" py="xl">
      <title>Choose a password - Ornament Keeper</title>
      <Title order={1} ta="center" mt="xl" mb="xl">
        Choose a password
      </Title>
      {link.data ? (
        <Card padding="lg" shadow="sm">
          <PasswordForm token={token} username={link.data.username} onDone={onDone} />
        </Card>
      ) : link.error ? (
        <>
          <ErrorMessage error={link.error} onRetry={hasStatus(link.error, 410) ? undefined : link.refetch} />
          <Button variant="subtle" fullWidth mt="md" onClick={onDone}>
            Go to Ornament Keeper
          </Button>
        </>
      ) : (
        <Loading />
      )}
    </Container>
  );
}

function PasswordForm({ token, username, onDone }: { token: string; username: string; onDone: () => void }) {
  const client = useQueryClient();
  const [password, setPassword] = useState("");
  const [needsCode, setNeedsCode] = useState(false);
  const save = useMutation({
    mutationFn: async () => {
      if ((await api.setPassword(token, password))?.needsCode) {
        setNeedsCode(true);
      } else {
        await startSession(client);
        onDone();
      }
    },
  });
  const fieldError = save.error instanceof ApiError ? save.error.fields.password : undefined;

  // The link is used up by now, so starting over means signing in.
  if (needsCode) return <CodeForm onDone={onDone} onStartOver={onDone} />;

  return (
    <form
      noValidate
      onSubmit={(event) => {
        event.preventDefault();
        if (!save.isPending) save.mutate();
      }}
    >
      <Stack>
        {save.isError && !fieldError && <ErrorMessage error={save.error} />}
        {/* A field, so password managers save the password under the right username. */}
        <TextInput label="Username" name="username" autoComplete="username" readOnly value={username} />
        <PasswordInput label="New password" name="password" autoComplete="new-password" autoFocus
          description="At least 12 characters. A few unrelated words work well."
          visibilityToggleButtonProps={{ "aria-label": "Show password" }}
          value={password} error={fieldError} onChange={(event) => setPassword(event.currentTarget.value)} />
        <Button type="submit" loading={save.isPending}>
          Save and sign in
        </Button>
        <Text c="dimmed" size="sm">
          Next time, sign in with this username and password.
        </Text>
      </Stack>
    </form>
  );
}
