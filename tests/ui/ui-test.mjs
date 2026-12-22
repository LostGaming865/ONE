// UI click-through test for the web UI with mock data.
// Run: (cd src/One.Web && npm run build && npx vite preview --port 4173) & then: npm i puppeteer-core && node tests/ui/ui-test.mjs /tmp
// Clicks through ONE's web UI (browser preview with mock data) and reports what does not behave.
import puppeteer from "puppeteer-core";

const BASE = "http://localhost:4173/";
const SHOTS = process.argv[2] || "/tmp";
const results = [];
const problems = [];
const consoleIssues = [];
const ok = (name, cond, detail = "") => {
  results.push(`${cond ? "PASS" : "FAIL"}  ${name}${detail ? "  (" + detail + ")" : ""}`);
  if (!cond) problems.push(name);
};
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

const browser = await puppeteer.launch({
  executablePath: "/usr/bin/google-chrome",
  headless: true,
  args: ["--no-sandbox", "--disable-gpu", "--hide-scrollbars"],
});
const page = await browser.newPage();
await page.setViewport({ width: 1200, height: 728 });
page.on("console", (m) => { if (["error", "warning", "warn"].includes(m.type())) consoleIssues.push(`${m.type()}: ${m.text()}`); });
page.on("pageerror", (e) => consoleIssues.push("pageerror: " + e.message));
page.on("response", (r) => { if (r.status() >= 400) consoleIssues.push(`http ${r.status()}: ${r.url()}`); });

const text = () => page.evaluate(() => document.body.innerText);
const mainText = () => page.evaluate(() => document.querySelector("main").innerText);
const switches = () => page.$$eval("main button[role=switch]", (els) => els.map((e) => e.getAttribute("data-state")));
const clickText = async (selector, label, opts) => {
  const handles = await page.$$(selector);
  for (const h of handles) {
    const t = await h.evaluate((e) => e.innerText.trim());
    if (t === label || t.startsWith(label) || t.split("\n").includes(label)) { await h.click(opts); return true; }
  }
  throw new Error(`no ${selector} with text ${label}`);
};

await page.goto(BASE, { waitUntil: "networkidle0" });
await page.waitForFunction(() => document.querySelector("main h1"));

// ---- Sidebar
const sidebar = await page.$eval("aside", (e) => e.innerText);
ok("Sidebar shows installed sims", sidebar.includes("iRacing") && sidebar.includes("Assetto Corsa"));
ok("Sidebar hides sims that are not installed", !sidebar.includes("Le Mans Ultimate") && !sidebar.includes("Automobilista 2") && !sidebar.includes("Competizione"));
ok("First installed sim opens", (await page.$eval("main h1", (e) => e.innerText)) === "iRacing");
await page.screenshot({ path: `${SHOTS}/ui-sim.png` });

// Hover turns a sidebar entry lime.
const navBtn = (await page.$$("aside nav button"))[3]; // "Detected apps" etc. come later; [3] is a page entry or the add button
await navBtn.hover();
await sleep(250);
const hoverBg = await navBtn.evaluate((e) => getComputedStyle(e).backgroundColor);
ok("Sidebar hover is lime", hoverBg === "rgb(228, 242, 34)", hoverBg);

// ---- Custom game: add, ask before removing, remove
await clickText("aside button", "Add custom game");
await sleep(200);
await clickText("aside button", "MyRacer");
await sleep(100);
await clickText("main button", "Remove");
await sleep(100);
ok("Remove asks first", (await mainText()).includes("Really remove?") && (await page.$eval("aside", (e) => e.innerText)).includes("MyRacer"));
await page.setViewport({ width: 960, height: 568 });
ok("Remove button fits the smallest window", await page.evaluate(() => { const m = document.querySelector("main"); return m.scrollWidth <= m.clientWidth; }));
await page.screenshot({ path: `${SHOTS}/ui-custom.png` });
await page.setViewport({ width: 1200, height: 728 });
await clickText("main button", "Really remove?");
await sleep(300);
ok("Removed game is gone and another one opens", !(await page.$eval("aside", (e) => e.innerText)).includes("MyRacer")
  && (await page.$eval("main h1", (e) => e.innerText)) === "iRacing");
ok("Built-in games have no Remove button", !(await mainText()).split("\n").includes("Remove"));

// ---- Sim page: switches
let s0 = await switches();
ok("Profile shows 3 apps with 2 switches each", s0.length === 6, s0.join(","));
// Separate clicks 20 ms apart, faster than ONE answers (like a quick user).
const clickNth = (sel, i) => page.evaluate((sel, i) => document.querySelectorAll(sel)[i].click(), sel, i);
await clickNth("main button[role=switch]", 2); // Trading Paints: close after
await sleep(20);
await clickNth("main button[role=switch]", 3); // Trading Paints: enabled
await sleep(400);
let s1 = await switches();
ok("Two quick switch clicks both stick", s1[2] === "unchecked" && s1[3] === "unchecked", s1.join(","));
await clickNth("main button[role=switch]", 2); await sleep(20); await clickNth("main button[role=switch]", 3);
await sleep(400);
ok("Switches turn back on", (await switches()).slice(2, 4).join() === "checked,checked");

// Stepper: two quick clicks on "Increase" for Garage 61 (5 s -> 15 s)
for (let i = 0; i < 2; i++) { await clickNth('main button[aria-label="Increase"]', 0); await sleep(20); }
await sleep(400);
let delays = await page.$$eval("main button[aria-label=Increase]", (els) => els.map((e) => e.previousElementSibling.innerText));
ok("Delay stepper counts both quick clicks", delays[0] === "15 s", delays.join(" | "));
for (let i = 0; i < 4; i++) { await clickNth('main button[aria-label="Decrease"]', 0); await sleep(20); }
await sleep(400);
delays = await page.$$eval("main button[aria-label=Increase]", (els) => els.map((e) => e.previousElementSibling.innerText));
ok("Delay stepper stops at 0 s", delays[0] === "0 s", delays.join(" | "));
const lessDisabled = await page.$eval('main button[aria-label="Decrease"]', (e) => e.disabled);
ok("Minus is disabled at 0 s", lessDisabled);

// Admin shield toggles
const shieldBefore = await page.$$eval("main svg.lucide-shield-check", (e) => e.length);
const shields = await page.$$("main button.text-ash svg.lucide-shield");
await (await shields[0].evaluateHandle((s) => s.closest("button"))).click();
await sleep(300);
const shieldAfter = await page.$$eval("main svg.lucide-shield-check", (e) => e.length);
ok("As-admin shield turns on", shieldAfter === shieldBefore + 1, `${shieldBefore} -> ${shieldAfter}`);

// Add app from the dropdown
await clickText("main button", "Add app");
await page.waitForSelector("[role=menu]");
const menuText = await page.$eval("[role=menu]", (e) => e.innerText);
ok("Add-app menu lists detected apps and marks added ones", menuText.includes("HYMO") && menuText.includes("Already in profile"));
await clickText("[role=menuitem]", "HYMO Auto Installer");
await sleep(300);
ok("Detected app is added to the profile", (await mainText()).includes("HYMO Auto Installer") && (await switches()).length === 8);

// Remove it again
const trash = await page.$$("main svg.lucide-trash2, main svg.lucide-trash-2");
await (await trash[trash.length - 1].evaluateHandle((s) => s.closest("button"))).click();
await sleep(300);
ok("App is removed from the profile", !(await mainText()).includes("HYMO Auto Installer") && (await switches()).length === 6);

// Test profile
await clickText("main button", "Test profile");
await sleep(300);
ok("Test profile starts", (await mainText()).includes("Stop test") && (await mainText()).includes("Test running"));
await clickText("main button", "Stop test");
await sleep(300);
ok("Test profile stops", (await mainText()).includes("Test profile"));

// Launch the sim
await clickText("main button", "Launch");
await sleep(300);
ok("Launched sim shows as running", (await mainText()).includes("Running") && (await mainText()).includes("Show"));
const railSims = await page.$$eval("aside:last-of-type button", (b) => b.length);
ok("Rail shows the launched sim too", railSims >= 5, `${railSims} buttons`);

// ---- Rail: right-click closes an app, Kill all closes the rest
const railText0 = await page.$$eval("aside:last-of-type button", (b) => b.length);
const railButtons = await page.$$("aside:last-of-type button");
// sims first (2), then apps (3), then Kill all
await railButtons[2].click({ button: "right" });
await sleep(300);
const railText1 = await page.$$eval("aside:last-of-type button", (b) => b.length);
ok("Right-click closes an app in the rail", railText1 === railText0 - 1, `${railText0} -> ${railText1}`);
await railButtons[railButtons.length - 1].hover();
await clickText("aside:last-of-type button", "Kill all");
await sleep(100);
const killBusy = await page.$eval("aside:last-of-type .mt-auto button", (e) => e.disabled);
ok("Kill all is busy while closing", killBusy);
await sleep(600);
const appsLeft = await page.$$eval("aside:last-of-type button", (b) => b.length);
const killDisabled = await page.$eval("aside:last-of-type .mt-auto button", (e) => e.disabled);
ok("Kill all closes every app, sims stay", appsLeft === 3 && killDisabled, `${appsLeft} buttons left`);
await page.mouse.move(600, 400); // leave first: a tooltip closed by a click reopens only on a new hover
await sleep(150);
await page.hover("aside:last-of-type .mt-auto");
await sleep(700);
const tip = await page.evaluate(() => document.querySelector("[role=tooltip]")?.innerText ?? "");
ok("Disabled Kill all still explains itself", tip.includes("No sim racing apps open"), JSON.stringify(tip));
await page.mouse.move(600, 400);

// ---- Pages
for (const [label, expect] of [["Detected apps", "HYMO"], ["Downloads", "Recommended based on your hardware"], ["Settings", "Close timeout"], ["Log", "Kill all"]]) {
  await clickText("aside nav button", label);
  await sleep(250);
  const t = await mainText();
  ok(`${label} page opens`, t.includes(expect));
  await page.screenshot({ path: `${SHOTS}/ui-${label.toLowerCase().replace(/ /g, "-")}.png` });
}

// ---- Detected apps: Windows autostart switch per app
await clickText("aside nav button", "Detected apps");
await sleep(250);
const auto0 = await switches();
ok("Every detected app has an autostart switch showing Windows' state", auto0.join(",") === "checked,unchecked,unchecked", auto0.join(","));
await page.evaluate(() => document.querySelectorAll("main button[role=switch]").forEach((b) => b.click()));
await sleep(20);
const autoBusy = await page.$$eval("main button[role=switch]", (els) => els.map((e) => e.disabled));
ok("Autostart switch is disabled while ONE changes it", autoBusy.every(Boolean), autoBusy.join(","));
await sleep(400);
const auto1 = await switches();
ok("Autostart switches flip", auto1.join(",") === "unchecked,checked,checked", auto1.join(","));
const hymoRow = (await page.$$("main button[role=switch]"))[2];
await hymoRow.hover();
await sleep(700);
const autoTip = await page.evaluate(() => document.querySelector("[role=tooltip]")?.innerText ?? "");
ok("Autostart tooltip says ONE added the entry", autoTip.includes("added by ONE"), JSON.stringify(autoTip));
await page.mouse.move(600, 400);
await page.screenshot({ path: `${SHOTS}/ui-detected-autostart.png` });
await page.evaluate(() => document.querySelectorAll("main button[role=switch]")[2].click());
await sleep(400);
ok("Turning ONE's own entry off removes it", (await switches())[2] === "unchecked");

// ---- Downloads: buttons only open the publisher's website
await clickText("aside nav button", "Downloads");
await sleep(200);
const rows = await page.$$("main section");
const recText = await rows[0].evaluate((e) => e.innerText);
ok("Recommended section lists the matching hardware app first", recText.includes("Simagic") && recText.includes("Simagic hardware connected"));
const dl = await page.$$eval("main button", (bs) => bs.map((b) => b.innerText.trim()));
ok("Apps show a Website button, web services Open, nothing says Download", dl.includes("Website") && dl.includes("Open") && !dl.includes("Download"), dl.join(","));
const racelab = await page.evaluateHandle(() => [...document.querySelectorAll("main section > div > div")].find((r) => r.innerText.includes("RaceLab")));
await page.evaluate((r) => r.querySelector("button").focus(), racelab);
await sleep(700);
const dlTip = await page.evaluate(() => document.querySelector("[role=tooltip]")?.innerText ?? "");
ok("Website button says which site it opens", dlTip.includes("Opens racelab.app"), JSON.stringify(dlTip));
await page.evaluate((r) => r.querySelector("button").click(), racelab);
await sleep(200);
const after1 = await page.evaluate((r) => ({ disabled: r.querySelector("button").disabled, text: r.innerText }), racelab);
ok("Website button shows no download progress and stays clickable", !after1.disabled && !/%|Done|Finding/.test(after1.text), after1.text.replace(/\n/g, " | "));

// ---- Settings
await clickText("aside nav button", "Settings");
await sleep(200);
const before = await switches();
for (let i = 0; i < before.length; i++) {
  await page.evaluate((i) => document.querySelectorAll("main button[role=switch]")[i].click(), i);
  await sleep(150);
}
await sleep(300);
const after = await switches();
ok("Every settings switch flips", after.every((v, i) => v !== before[i]), `${before} -> ${after}`);
for (let i = 0; i < 70; i++) { await clickNth('main button[aria-label="Increase"]', 0); await sleep(10); }
await sleep(1500);
const grace = await page.$eval('main button[aria-label="Increase"]', (e) => e.previousElementSibling.innerText);
ok("Close timeout stops at 60 s", grace === "60 s", grace);

// ---- Rescan
const rescan = await page.$("aside button[title='Scan again']");
await rescan.click();
await sleep(100);
const scanning = await page.evaluate(() => document.body.innerText.includes("Scanning"));
await sleep(700);
const scanned = await page.evaluate(() => !document.body.innerText.includes("Scanning"));
ok("Scan again shows Scanning and finishes", scanning && scanned);

// ---- Smallest window: nothing may stick out sideways
await page.setViewport({ width: 960, height: 568 });
for (const label of ["iRacing", "Detected apps", "Downloads", "Settings", "Log"]) {
  await clickText("aside button", label);
  await sleep(250);
  const overflow = await page.evaluate(() => {
    const m = document.querySelector("main");
    return { main: m.scrollWidth - m.clientWidth, body: document.body.scrollWidth - document.body.clientWidth };
  });
  ok(`No sideways overflow at 960 px: ${label}`, overflow.main <= 0 && overflow.body <= 0, JSON.stringify(overflow));
}
await clickText("aside button", "iRacing");
await sleep(250);
await page.screenshot({ path: `${SHOTS}/ui-sim-960.png` });

await browser.close();
console.log(results.join("\n"));
console.log("\nconsole/page issues:", consoleIssues.length ? "\n" + consoleIssues.join("\n") : "none");
console.log(problems.length ? `\n${problems.length} FAILED` : "\nall passed");
