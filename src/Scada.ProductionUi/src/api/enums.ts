// SDS-JOB-68 — Job send state names by integer value
export const jobSendStateNames: Readonly<Record<number, string>> = {
  0: "Not sent",
  1: "Sent",
  2: "Send failed",
};
