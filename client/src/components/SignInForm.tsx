import { Button, PasswordInput, Stack, TextInput } from "@mantine/core";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { api } from "../api";
import { forgetCollection, userQuery } from "../queries";
import { ErrorMessage } from "./Status";

export function SignInForm() {
  const client = useQueryClient();
  const previousUser = client.getQueryData(userQuery.queryKey);
  const [email, setEmail] = useState(previousUser?.email ?? "");
  const [password, setPassword] = useState("");

  const signIn = useMutation({
    mutationFn: async () => {
      await api.signIn(email, password);
      return api.getUser();
    },
    onSuccess: async (user) => {
      if (user.email !== previousUser?.email) forgetCollection(client);
      client.setQueryData(userQuery.queryKey, { ...user, expired: false });
      await client.invalidateQueries({ predicate: (query) => query.queryKey[0] !== "user" });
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
        <TextInput label="Email" type="email" name="email" autoComplete="username" required withAsterisk={false}
          value={email} onChange={(event) => setEmail(event.currentTarget.value)} />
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
