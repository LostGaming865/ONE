import React from "react";
import ReactDOM from "react-dom/client";
import App from "./App";
import "./index.css";

// No browser context menu / text selection feel: this is an app, not a web page.
window.addEventListener("contextmenu", (e) => e.preventDefault());

ReactDOM.createRoot(document.getElementById("root")!).render(
  <React.StrictMode>
    <App />
  </React.StrictMode>,
);
