import { useState } from "react";
import { photoUrl, type Ornament } from "../api";
import { PhotoPlaceholder } from "./PhotoPlaceholder";

/** An ornament's photo, or a drawing when there is none or it does not load. */
export function Photo({ ornament, size }: { ornament: Ornament; size: "full" | "thumbnail" }) {
  const { photoId, name } = ornament;
  const [failedId, setFailedId] = useState<string | null>(null);
  if (!photoId || failedId === photoId) return <PhotoPlaceholder />;
  return (
    <img
      key={photoId}
      src={photoUrl(photoId, size)}
      // On a card the name is right below, so describing the photo too would only repeat it.
      alt={size === "full" ? `Photo of ${name}` : ""}
      loading={size === "full" ? "eager" : "lazy"}
      decoding="async"
      className="picture"
      onError={() => setFailedId(photoId)}
    />
  );
}
