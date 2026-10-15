import { Body1, Button, Caption1, MessageBar, MessageBarBody, Spinner } from "@fluentui/react-components";
import { ArrowUploadRegular, CopyRegular, DeleteRegular } from "@fluentui/react-icons";
import { useRef, useState } from "react";
import { useI18n } from "../i18n";
import { errorText, useLoad, usePortal } from "../lib/context";
import type { LibraryImage } from "../lib/types";

/** Knjižnica slik: logotipi, pasice in druge slike z javnim naslovom za uporabo v podpisih. */
export function ImagesPage() {
  const { t, formatDateTime } = useI18n();
  const { api } = usePortal();
  const images = useLoad(() => api.images(), []);
  const fileInput = useRef<HTMLInputElement>(null);
  const [busy, setBusy] = useState(false);
  const [message, setMessage] = useState<{ intent: "success" | "error"; text: string } | null>(null);

  const upload = async (files: FileList | null) => {
    if (!files?.length) return;
    setBusy(true);
    try {
      for (const file of Array.from(files)) await api.uploadImage(file);
      setMessage({ intent: "success", text: t("images.uploaded", { n: files.length }) });
      images.reload();
    } catch (error) {
      setMessage({ intent: "error", text: errorText(error) });
    } finally {
      setBusy(false);
      if (fileInput.current) fileInput.current.value = "";
    }
  };

  const copy = async (image: LibraryImage) => {
    try {
      await navigator.clipboard.writeText(image.url);
      setMessage({ intent: "success", text: t("images.copied") });
    } catch {
      setMessage({ intent: "error", text: image.url });
    }
  };

  const remove = async (image: LibraryImage) => {
    if (!window.confirm(t("images.confirmDelete"))) return;
    try {
      await api.deleteImage(image.id);
      images.reload();
    } catch (error) {
      setMessage({ intent: "error", text: errorText(error) });
    }
  };

  return (
    <div className="page">
      <div className="page-header">
        <div>
          <h1>{t("images.title")}</h1>
          <Caption1 className="muted">{t("images.subtitle")}</Caption1>
        </div>
        <div>
          <input ref={fileInput} type="file" accept="image/png,image/jpeg,image/gif" multiple hidden onChange={(e) => void upload(e.target.files)} />
          <Button appearance="primary" icon={<ArrowUploadRegular />} disabled={busy} onClick={() => fileInput.current?.click()}>
            {t("images.upload")}
          </Button>
        </div>
      </div>

      {message && (
        <MessageBar intent={message.intent} style={{ marginBottom: 16 }}>
          <MessageBarBody>{message.text}</MessageBarBody>
        </MessageBar>
      )}
      {(images.loading || busy) && <Spinner />}
      {images.error && (
        <MessageBar intent="error">
          <MessageBarBody>{images.error}</MessageBarBody>
        </MessageBar>
      )}
      {images.data?.length === 0 && <Body1 className="muted">{t("images.empty")}</Body1>}
      {images.data && images.data.length > 0 && (
        <div className="image-grid">
          {images.data.map((image) => (
            <figure key={image.id} className="image-card">
              <div className="image-preview">
                <img src={image.url} alt={image.originalName ?? ""} loading="lazy" />
              </div>
              <figcaption>
                <Body1 className="image-name">{image.originalName ?? image.fileName}</Body1>
                <Caption1 className="muted">
                  {t(`images.kind.${image.kind}`)} · {Math.max(1, Math.round(image.size / 1024))} KB · {formatDateTime(image.uploadedUtc)}
                </Caption1>
                <div className="row" style={{ gap: 4, marginTop: 8 }}>
                  <Button size="small" icon={<CopyRegular />} onClick={() => void copy(image)}>
                    {t("images.copy")}
                  </Button>
                  <Button size="small" appearance="subtle" icon={<DeleteRegular />} aria-label={t("images.delete")} onClick={() => void remove(image)} />
                </div>
              </figcaption>
            </figure>
          ))}
        </div>
      )}
    </div>
  );
}
