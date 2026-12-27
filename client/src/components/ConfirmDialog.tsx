import { Button, Modal, Stack, Text } from "@mantine/core";
import type { ReactNode } from "react";

interface Props {
  opened: boolean;
  title: string;
  message: ReactNode;
  confirmLabel: string;
  cancelLabel: string;
  isPending?: boolean;
  onConfirm: () => void;
  onCancel: () => void;
}

export function ConfirmDialog(props: Props) {
  return (
    <Modal opened={props.opened} onClose={props.onCancel} title={props.title} centered withCloseButton={false}>
      <Stack>
        <Text component="div" className="typed-text">{props.message}</Text>
        {/* First, so it has focus and pressing Enter by accident changes nothing. */}
        <Button variant="light" onClick={props.onCancel}>
          {props.cancelLabel}
        </Button>
        <Button color="#a92b25" loading={props.isPending} onClick={props.onConfirm}>
          {props.confirmLabel}
        </Button>
      </Stack>
    </Modal>
  );
}
