import { renderToString } from "react-dom/server";
import App from "./App";

/** Used at build time to write the page as plain HTML (fast first paint, readable for search engines). */
export function render() {
  return renderToString(<App />);
}
