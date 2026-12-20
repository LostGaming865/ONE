import { StrictMode } from "react";
import { createRoot, hydrateRoot } from "react-dom/client";
import App from "./App";
import "./index.css";

const root = document.getElementById("root")!;
const app = (
  <StrictMode>
    <App />
  </StrictMode>
);
// The built page already holds the rendered HTML (scripts/prerender.mjs); React takes it over.
if (root.firstElementChild) hydrateRoot(root, app);
else createRoot(root).render(app);
