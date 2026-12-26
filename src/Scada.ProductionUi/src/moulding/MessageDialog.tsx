import {
  Button,
  Dialog,
  DialogActions,
  DialogBody,
  DialogContent,
  DialogSurface,
  DialogTitle,
  Field,
  Input,
  makeStyles,
  tokens,
} from "@fluentui/react-components";
import { useState, type FormEvent } from "react";
import type { MesMessage } from "../api/mouldingApi";
import { texts } from "../texts";

const useStyles = makeStyles({
  form: {
    display: "flex",
    flexDirection: "column",
    gap: tokens.spacingVerticalM,
  },
});

/** Form for a message to the machine's screen. */
// SDS-MLD-87 — Send only with text and valid severity
export function MessageDialog({ onSend, onCancel }: { onSend: (message: MesMessage) => void; onCancel: () => void }) {
  const styles = useStyles();
  const [text, setText] = useState("");
  const [severity, setSeverity] = useState("500");
  const [id, setId] = useState("");

  const number = Number(severity);
  // SDS-MLD-87 — Send only with text and valid severity
  const valid = text.trim() !== "" && Number.isInteger(number) && number >= 1 && number <= 1000;

  const send = (event: FormEvent) => {
    event.preventDefault();
    if (valid) {
      onSend({ id: id.trim(), message: text.trim(), severity: number });
    }
  };

  return (
    <Dialog open onOpenChange={(_, data) => (data.open ? undefined : onCancel())}>
      <DialogSurface>
        <form noValidate onSubmit={send}>
          <DialogBody>
            <DialogTitle>{texts.faceplateActions.setMessage}</DialogTitle>
            <DialogContent className={styles.form}>
              <Field label={texts.messageText} required>
                <Input value={text} onChange={(_, data) => setText(data.value)} />
              </Field>
              <Field label={texts.messageSeverity} required>
                <Input
                  type="number"
                  min={1}
                  max={1000}
                  value={severity}
                  onChange={(_, data) => setSeverity(data.value)}
                />
              </Field>
              <Field label={texts.messageId}>
                <Input value={id} onChange={(_, data) => setId(data.value)} />
              </Field>
            </DialogContent>
            <DialogActions>
              <Button type="button" onClick={onCancel}>
                {texts.cancel}
              </Button>
              <Button type="submit" appearance="primary" disabled={!valid}>
                {texts.send}
              </Button>
            </DialogActions>
          </DialogBody>
        </form>
      </DialogSurface>
    </Dialog>
  );
}
