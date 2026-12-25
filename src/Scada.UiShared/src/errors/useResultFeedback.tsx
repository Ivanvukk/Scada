import { Toast, ToastTitle, useToastController } from "@fluentui/react-components";
import { useCallback, useState } from "react";
import type { ApiResult } from "../api/apiResult";
import { toasterId } from "./toaster";

/** Feedback of a screen on unreachable and serverError results. */
export interface ResultFeedback {
  /** True while the last reported result was unreachable. */
  unreachable: boolean;
  /** Reports one API result of the screen. */
  report: (result: ApiResult<unknown>) => void;
}

/** Shows the unreachable banner state and the request-failed toast for the results of a screen. */
// SDS-PUI-16 — Request-failed text passed in
export function useResultFeedback(requestFailed: string): ResultFeedback {
  const [unreachable, setUnreachable] = useState(false);
  const { dispatchToast } = useToastController(toasterId);
  const report = useCallback(
    (result: ApiResult<unknown>) => {
      // SDS-UI-46 — Banner on any unreachable result
      setUnreachable(result.kind === "unreachable");
      // SDS-UI-57 — Error toast on a serverError result
      if (result.kind === "serverError") {
        dispatchToast(
          <Toast>
            <ToastTitle>{requestFailed}</ToastTitle>
          </Toast>,
          { intent: "error" },
        );
      }
    },
    [dispatchToast, requestFailed],
  );
  return { unreachable, report };
}
