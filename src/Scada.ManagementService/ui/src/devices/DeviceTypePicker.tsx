import {
  Button,
  Card,
  Dialog,
  DialogActions,
  DialogBody,
  DialogContent,
  DialogSurface,
  DialogTitle,
  makeStyles,
  Subtitle2,
  Text,
  tokens,
} from "@fluentui/react-components";
import { deviceTypeNames } from "../api/enums";
import { texts } from "../texts";

const useStyles = makeStyles({
  // SDS-UI-72 — Auto-fill card grid, 3 columns where the width allows
  grid: {
    display: "grid",
    gridTemplateColumns: "repeat(auto-fill, minmax(10rem, 1fr))",
    gap: tokens.spacingHorizontalM,
  },
});

/** Props of {@link DeviceTypePicker}. */
export interface DeviceTypePickerProps {
  open: boolean;
  /** Called with the DeviceType number of the selected card. */
  onChoose: (deviceType: number) => void;
  onCancel: () => void;
}

const deviceTypes = Object.keys(deviceTypeNames).map(Number);

/** Dialog that offers one card per device type. */
// SDS-UI-71 — Dialog with one Card per deviceTypeNames entry
export function DeviceTypePicker({ open, onChoose, onCancel }: DeviceTypePickerProps) {
  const styles = useStyles();
  return (
    <Dialog open={open} onOpenChange={(_, data) => (data.open ? undefined : onCancel())}>
      <DialogSurface>
        <DialogBody>
          <DialogTitle>{texts.chooseDeviceType}</DialogTitle>
          <DialogContent>
            <div className={styles.grid}>
              {deviceTypes.map((deviceType) => (
                <Card
                  key={deviceType}
                  role="button"
                  // SDS-UI-74 — Selecting a card returns its type number
                  onClick={() => onChoose(deviceType)}
                  onKeyDown={(event) => {
                    if (event.key === "Enter" || event.key === " ") {
                      event.preventDefault();
                      onChoose(deviceType);
                    }
                  }}
                >
                  {
                    // SDS-UI-73 — Type name and its description line
                    <Subtitle2>{deviceTypeNames[deviceType]}</Subtitle2>
                  }
                  <Text>{texts.deviceTypeDescriptions[deviceType]}</Text>
                </Card>
              ))}
            </div>
          </DialogContent>
          <DialogActions>
            {
              // SDS-UI-75 — Cancel closes without a choice
              <Button onClick={onCancel}>{texts.cancel}</Button>
            }
          </DialogActions>
        </DialogBody>
      </DialogSurface>
    </Dialog>
  );
}
