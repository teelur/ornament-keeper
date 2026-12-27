import { Button, FileButton, Group, Stack, Text } from "@mantine/core";
import { useEffect, useRef, useState } from "react";
import { maxPhotoBytes, photoUrl } from "../api";
import { PhotoPlaceholder } from "./PhotoPlaceholder";

/** A newly chosen file, null to remove the photo, or undefined to leave it as it is. */
export type PhotoChange = File | null | undefined;

interface Props {
  /** The photo the ornament has now. */
  photoId: string | null;
  change: PhotoChange;
  disabled: boolean;
  onChange: (change: PhotoChange) => void;
}

export function PhotoField({ photoId, change, disabled, onChange }: Props) {
  const resetInput = useRef<() => void>(null);
  const [isTooLarge, setIsTooLarge] = useState(false);
  const [previewUrl, setPreviewUrl] = useState<string>();
  const [hasNoPreview, setHasNoPreview] = useState(false);

  useEffect(() => {
    setHasNoPreview(false);
    if (!change) return setPreviewUrl(undefined);
    const url = URL.createObjectURL(change);
    setPreviewUrl(url);
    return () => URL.revokeObjectURL(url);
  }, [change]);

  function choose(file: File | null) {
    resetInput.current?.(); // Allows choosing the same file again.
    if (!file) return;
    const tooLarge = file.size > maxPhotoBytes;
    setIsTooLarge(tooLarge);
    if (!tooLarge) onChange(file);
  }

  const hasPhoto = change !== undefined ? change !== null : photoId !== null;
  const src = change ? previewUrl : hasPhoto && photoId ? photoUrl(photoId, "thumbnail") : undefined;

  return (
    <div role="group" aria-label="Photo">
      <Group wrap="nowrap" align="center">
        <div className="photo-preview">
          {src && !hasNoPreview ? (
            <img src={src} alt="Chosen photo" className="picture" onError={() => setHasNoPreview(true)} />
          ) : (
            <PhotoPlaceholder />
          )}
        </div>
        <Stack gap="xs" align="flex-start">
          <FileButton accept="image/*,.heic,.heif" disabled={disabled} resetRef={resetInput} onChange={choose}>
            {(props) => (
              <Button variant="light" disabled={disabled} {...props}>
                {hasPhoto ? "Change photo" : "Add a photo"}
              </Button>
            )}
          </FileButton>
          {hasPhoto && (
            <Button variant="subtle" color="#a92b25" disabled={disabled} onClick={() => onChange(photoId ? null : undefined)}>
              Remove photo
            </Button>
          )}
        </Stack>
      </Group>
      {isTooLarge && (
        <Text c="var(--mantine-color-error)" mt="xs" role="alert">
          This photo is too large. Choose one under 25 MB.
        </Text>
      )}
      {change && hasNoPreview && (
        <Text c="dimmed" size="sm" mt="xs">
          This browser cannot show a preview, but the photo will still be added.
        </Text>
      )}
    </div>
  );
}
