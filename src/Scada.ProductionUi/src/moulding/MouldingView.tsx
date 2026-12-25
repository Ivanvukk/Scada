import { PageStack, UnreachableBanner, useApiLoad } from "@scada/ui-shared";
import { Link } from "react-router";
import { getE77Devices } from "../api/mouldingApi";
import { texts } from "../texts";

/** The E77 devices, each a link to its faceplate. */
// SDS-MLD-26 — E77 devices loaded once and listed by name
export function MouldingView() {
  const devicesLoad = useApiLoad(getE77Devices, []);
  const result = devicesLoad.result;

  return (
    <PageStack>
      {
        // SDS-MLD-45 — Unreachable message
        <UnreachableBanner show={result?.kind === "unreachable"} text={texts.tagServiceUnreachable} />
      }
      {
        // SDS-MLD-45 — Request failed message
        <UnreachableBanner show={result?.kind === "serverError"} text={texts.requestFailed} />
      }
      {result?.kind === "ok" && (
        <ul>
          {result.value.map((device) => (
            <li key={device.id}>
              {
                // SDS-MLD-27 — Device name links to its faceplate
                <Link to={`/moulding/${encodeURIComponent(device.id)}`}>{device.name}</Link>
              }
            </li>
          ))}
        </ul>
      )}
    </PageStack>
  );
}
