import { Button, Stack, Text, TextInput } from "@mantine/core";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { api, hasStatus } from "../api";
import { startSession } from "../queries";
import { ErrorMessage } from "./Status";

/** The second step of signing in, for accounts that have it. */
export function CodeForm({ onDone, onStartOver }: { onDone?: () => void; onStartOver: () => void }) {
  const client = useQueryClient();
  const [code, setCode] = useState("");
  const [isRecovery, setIsRecovery] = useState(false);
  const send = useMutation({
    mutationFn: async () => {
      await api.sendCode(code);
      await startSession(client);
    },
    onSuccess: onDone,
    onError: () => setCode(""),
  });

  return (
    <form
      onSubmit={(event) => {
        event.preventDefault();
        if (!send.isPending) send.mutate();
      }}
    >
      <Stack>
        {send.isError && <ErrorMessage error={send.error} />}
        <Text>
          {isRecovery
            ? "Enter one of the recovery codes you saved. Each one works once."
            : "Enter the 6-digit code from your authenticator app."}
        </Text>
        <TextInput key={String(isRecovery)} label={isRecovery ? "Recovery code" : "Code"} name="code" required
          withAsterisk={false} autoFocus autoComplete={isRecovery ? "off" : "one-time-code"}
          inputMode={isRecovery ? "text" : "numeric"} autoCapitalize={isRecovery ? "characters" : "none"}
          autoCorrect="off" spellCheck={false}
          value={code} onChange={(event) => setCode(event.currentTarget.value)} />
        {/* After too long, only the password can start it again. */}
        {hasStatus(send.error, 410) ? (
          <Button onClick={onStartOver}>Start over</Button>
        ) : (
          <Button type="submit" loading={send.isPending}>
            Sign in
          </Button>
        )}
        <Button variant="subtle"
          onClick={() => {
            setIsRecovery(!isRecovery);
            setCode("");
            send.reset();
          }}>
          {isRecovery ? "Use your authenticator app" : "Use a recovery code"}
        </Button>
      </Stack>
    </form>
  );
}
