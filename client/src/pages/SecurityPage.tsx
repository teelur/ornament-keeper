import { Anchor, Button, Card, Code, Container, Image, PasswordInput, Stack, Text, TextInput, Title } from "@mantine/core";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { renderSVG } from "uqr";
import { api, ApiError } from "../api";
import { PageHeader } from "../components/PageHeader";
import { ErrorMessage } from "../components/Status";
import { twoFactorQuery, userQuery } from "../queries";

type Step =
  | { kind: "status" }
  | { kind: "password"; action: "setup" | "codes" | "disable" }
  | { kind: "scan"; secret: string; uri: string }
  | { kind: "codes"; codes: string[] };

/** Where people turn two-step sign-in on and off. */
export function SecurityPage() {
  const client = useQueryClient();
  const { data: user } = useQuery(userQuery);
  const [step, setStep] = useState<Step>({ kind: "status" });
  const status = () => setStep({ kind: "status" });
  const setOn = (hasTwoFactor: boolean) => {
    client.setQueryData(userQuery.queryKey, (current) => current && { ...current, hasTwoFactor });
    client.invalidateQueries({ queryKey: twoFactorQuery.queryKey });
  };

  return (
    <Container component="main" size="xs" py="md">
      <PageHeader title="Security" />
      <Card padding="lg" shadow="sm">
        <Stack>
          <Title order={2} size="h3">Two-step sign-in</Title>
          {step.kind === "status" && (
            <Status isOn={user!.hasTwoFactor} onChoose={(action) => setStep({ kind: "password", action })} />
          )}
          {step.kind === "password" && (
            <PasswordStep key={step.action} action={step.action} onNext={setStep} onTurnedOff={() => (setOn(false), status())}
              onCancel={status} />
          )}
          {step.kind === "scan" && (
            <ScanStep secret={step.secret} uri={step.uri} onCancel={status}
              onTurnedOn={(codes) => {
                setStep({ kind: "codes", codes });
                setOn(true);
              }} />
          )}
          {step.kind === "codes" && (
            <RecoveryCodes codes={step.codes}
              onDone={() => {
                client.invalidateQueries({ queryKey: twoFactorQuery.queryKey });
                status();
              }} />
          )}
        </Stack>
      </Card>
    </Container>
  );
}

function Status({ isOn, onChoose }: { isOn: boolean; onChoose: (action: "setup" | "codes" | "disable") => void }) {
  const { data } = useQuery({ ...twoFactorQuery, enabled: isOn });
  if (!isOn) {
    return (
      <>
        <Text>
          Off. Turn it on to need a code from your phone as well as your password, so a stolen password is not enough to
          get in.
        </Text>
        <Button onClick={() => onChoose("setup")}>Turn on</Button>
      </>
    );
  }
  return (
    <>
      <Text>On. Signing in needs your password and a code from your authenticator app.</Text>
      {data && (
        <Text c="dimmed">
          {data.recoveryCodesLeft} recovery {data.recoveryCodesLeft === 1 ? "code" : "codes"} left
        </Text>
      )}
      <Button variant="light" onClick={() => onChoose("codes")}>
        New recovery codes
      </Button>
      <Button variant="subtle" color="#a92b25" onClick={() => onChoose("disable")}>
        Turn off
      </Button>
    </>
  );
}

const passwordReasons = {
  setup: "Enter your password to start.",
  codes: "Enter your password to get new recovery codes. The old ones stop working.",
  disable: "Enter your password to turn off two-step sign-in.",
};

function PasswordStep({ action, onNext, onTurnedOff, onCancel }: {
  action: "setup" | "codes" | "disable";
  onNext: (step: Step) => void;
  onTurnedOff: () => void;
  onCancel: () => void;
}) {
  const [password, setPassword] = useState("");
  const send = useMutation({
    mutationFn: async () => {
      if (action === "setup") {
        onNext({ kind: "scan", ...(await api.setUpTwoFactor(password)) });
      } else if (action === "codes") {
        onNext({ kind: "codes", ...(await api.replaceRecoveryCodes(password)) });
      } else {
        await api.disableTwoFactor(password);
        onTurnedOff();
      }
    },
  });
  const fieldError = send.error instanceof ApiError ? send.error.fields.password : undefined;

  return (
    <form
      noValidate
      onSubmit={(event) => {
        event.preventDefault();
        if (!send.isPending) send.mutate();
      }}
    >
      <Stack>
        {send.isError && !fieldError && <ErrorMessage error={send.error} />}
        <Text>{passwordReasons[action]}</Text>
        <PasswordInput label="Password" name="password" autoComplete="current-password" autoFocus
          visibilityToggleButtonProps={{ "aria-label": "Show password" }}
          value={password} error={fieldError} onChange={(event) => setPassword(event.currentTarget.value)} />
        <Button type="submit" loading={send.isPending}>
          {action === "disable" ? "Turn off" : "Continue"}
        </Button>
        <Button variant="subtle" onClick={onCancel}>
          Cancel
        </Button>
      </Stack>
    </form>
  );
}

function ScanStep({ secret, uri, onTurnedOn, onCancel }: {
  secret: string;
  uri: string;
  onTurnedOn: (codes: string[]) => void;
  onCancel: () => void;
}) {
  const [code, setCode] = useState("");
  const enable = useMutation({
    mutationFn: () => api.enableTwoFactor(code),
    onSuccess: ({ codes }) => onTurnedOn(codes),
  });
  const fieldError = enable.error instanceof ApiError ? enable.error.fields.code : undefined;

  return (
    <form
      noValidate
      onSubmit={(event) => {
        event.preventDefault();
        if (!enable.isPending) enable.mutate();
      }}
    >
      <Stack>
        <Text>
          Add Ornament Keeper to an authenticator app, such as Passwords on an iPhone or Google Authenticator. On this
          device, <Anchor href={uri}>open your authenticator app</Anchor>. On another, scan this:
        </Text>
        <Image src={`data:image/svg+xml,${encodeURIComponent(renderSVG(uri))}`} alt="QR code for your authenticator app"
          w={220} mx="auto" />
        <Text>Or type in this key:</Text>
        {/* In groups of four, which is easier to copy by eye. Apps ignore the spaces. */}
        <Code block className="typed-text">{secret.match(/.{1,4}/g)!.join(" ")}</Code>
        {enable.isError && !fieldError && <ErrorMessage error={enable.error} />}
        <TextInput label="Code from the app" name="code" autoComplete="one-time-code" inputMode="numeric"
          value={code} error={fieldError} onChange={(event) => setCode(event.currentTarget.value)} />
        <Button type="submit" loading={enable.isPending}>
          Turn on
        </Button>
        <Button variant="subtle" onClick={onCancel}>
          Cancel
        </Button>
      </Stack>
    </form>
  );
}

function RecoveryCodes({ codes, onDone }: { codes: string[]; onDone: () => void }) {
  const [isCopied, setIsCopied] = useState(false);
  return (
    <>
      <Text fw={600}>Save these recovery codes now. They are not shown again.</Text>
      <Text>If you lose your phone, each one signs you in once. Keep them somewhere other than the phone.</Text>
      <Code block>{codes.join("\n")}</Code>
      {/* Browsers only offer this over HTTPS. Without it, the codes can be selected. */}
      {"clipboard" in navigator && (
        <Button variant="light"
          onClick={() => navigator.clipboard.writeText(codes.join("\n")).then(() => setIsCopied(true), () => {})}>
          {isCopied ? "Copied" : "Copy codes"}
        </Button>
      )}
      <Button onClick={onDone}>I have saved them</Button>
    </>
  );
}
