import { StrictMode } from "react";
import { createRoot } from "react-dom/client";
import { Hub } from "./app/hub";
import { localStore, MockBridge } from "./bridge/mock";
import { connectToHost } from "./bridge/webview";
import { App } from "./ui/App";
import { HubContext } from "./ui/useHub";
import "./ui/styles.css";

// The sample layouts, bundled with the site.
const samples = import.meta.glob("../layouts/*.json", { query: "?raw", import: "default", eager: true }) as Record<string, string>;

// Inside Anthony's MAUI app, talk to it; in a normal browser, use the mock (which saves to localStorage).
let hub: Hub;
const host = connectToHost((problem) => hub?.say(problem));
hub = new Hub(host ?? new MockBridge(localStore()), samples);
void hub.init();
(window as unknown as { overjoyed: Hub }).overjoyed = hub; // for poking at it from the console and the e2e tests

createRoot(document.getElementById("root")!).render(
  <StrictMode>
    <HubContext.Provider value={hub}>
      <App />
    </HubContext.Provider>
  </StrictMode>,
);
