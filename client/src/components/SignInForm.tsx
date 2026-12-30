import { Button, PasswordInput, Stack, TextInput } from "@mantine/core";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { api } from "../api";
import { startSession, userQuery } from "../queries";
import { CodeForm } from "./CodeForm";
import { ErrorMessage } from "./Status";

export function SignInForm() {
  const client = useQueryClient();
  const previousUser = client.getQueryData(userQuery.queryKey);
  const [username, setUsername] = useState(previousUser?.username ?? "");
  const [password, setPassword] = useState("");

  const [needsCode, setNeedsCode] = useState(false);

  const signIn = useMutation({
    mutationFn: async () => {
      if ((await api.signIn(username, password))?.needsCode) {
        setPassword("");
        setNeedsCode(true);
      } else {
        await startSession(client);
      }
    },
    onError: () => setPassword(""),
  });

  if (needsCode) return <CodeForm onStartOver={() => setNeedsCode(false)} />;

  return (
    <form
      onSubmit={(event) => {
        event.preventDefault();
        if (!signIn.isPending) signIn.mutate();
      }}
    >
      <Stack>
        {signIn.isError && <ErrorMessage error={signIn.error} />}
        <TextInput label="Username" name="username" autoComplete="username" required withAsterisk={false}
          autoCapitalize="none" autoCorrect="off" spellCheck={false}
          value={username} onChange={(event) => setUsername(event.currentTarget.value)} />
        <PasswordInput label="Password" name="password" autoComplete="current-password" required withAsterisk={false}
          visibilityToggleButtonProps={{ "aria-label": "Show password" }}
          value={password} onChange={(event) => setPassword(event.currentTarget.value)} />
        <Button type="submit" loading={signIn.isPending}>
          Sign in
        </Button>
      </Stack>
    </form>
  );
}
