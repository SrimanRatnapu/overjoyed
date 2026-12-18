import { createContext, useContext, useSyncExternalStore } from "react";
import type { Hub, HubState } from "../app/hub";

export const HubContext = createContext<Hub | null>(null);

export function useHub(): [HubState, Hub] {
  const hub = useContext(HubContext);
  if (!hub) throw new Error("useHub outside HubContext");
  const state = useSyncExternalStore(hub.subscribe, hub.getState);
  return [state, hub];
}
