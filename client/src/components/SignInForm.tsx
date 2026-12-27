import { Button, PasswordInput, Stack, TextInput } from "@mantine/core";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { api } from "../api";
import { startSession, userQuery } from "../queries";
import { ErrorMessage } from "./Status";

export function SignInForm() {
  const client = useQueryClient();
  const previousUser = client.getQueryData(userQuery.queryKey);
  const [username, setUsername] = useState(previousUser?.username ?? "");
  const [password, setPassword] = useState("");

  const signIn = useMutation({
    mutationFn: async () => {
      await api.signIn(username, password);
      await startSession(client);
    },
    onError: () => setPassword(""),
  });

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
