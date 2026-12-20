# ONE website

Landing and download page for ONE, live at https://lostgaming865.github.io/ONE/ (GitHub Pages, branch `gh-pages` of LostGaming865/ONE).

- `npm install`, then `npm run dev` for a local preview.
- `npm run build` reads the latest release from GitHub (version, size, date), builds the site and prerenders the HTML into `dist/`.
- Deploy: copy `dist/` (plus an empty `.nojekyll`) over the root of the `gh-pages` branch and push. Do not delete the old files in `assets/`: GitHub caches the page for 10 minutes, and a cached page still asks for the old file names. GitHub publishes it within a minute.
- The Download buttons always point at `releases/latest/download/ONE-Setup.exe`, so a new release needs no site change. The version shown is refreshed in the browser from the GitHub API.
- Screenshots in `public/shots/` come from the ONE UI (`src/One.Web`) with sample data (a racer called "Racer"), not from a real PC.
