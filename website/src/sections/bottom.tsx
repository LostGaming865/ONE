import { ArrowUpRight, Plus } from "lucide-react";
import { AppLogo, DownloadButton, GitHubMark, Logo, ReleaseLine } from "@/components/brand";
import { RELEASES_URL, REPO_URL, formatDate, type Release } from "@/lib/release";
import catalog from "@/data/catalog.json";

const STEPS = [
  {
    title: "Install",
    text: "Run ONE-Setup.exe. It installs ONE for your Windows user in a few seconds, without admin rights.",
  },
  {
    title: "Pick your apps",
    text: "Open a sim in the sidebar, click Add app and choose from the apps ONE found on your PC.",
  },
  {
    title: "Race",
    text: "Start your sim like always. ONE starts your apps, and closes them when you're done.",
  },
];

export function HowItWorks() {
  return (
    <section id="how" className="page mt-32 sm:mt-40" aria-labelledby="how-title">
      <div className="reveal max-w-[720px]">
        <p className="eyebrow">How it works</p>
        <h2 id="how-title" className="mt-4 text-[36px] leading-[1.05] tracking-display sm:text-[48px]">
          Set up once. Then just drive.
        </h2>
      </div>
      <ol className="reveal mt-14 grid border-t border-graphite md:grid-cols-3">
        {STEPS.map((s, i) => (
          <li
            key={s.title}
            className={`border-b border-graphite py-8 md:border-b-0 md:py-10 ${i > 0 ? "md:border-l md:pl-8" : ""} ${i < 2 ? "md:pr-8" : ""}`}
          >
            <span className="font-mono text-[13px] text-lime">0{i + 1}</span>
            <h3 className="mt-3 text-[20px] tracking-[-0.012em]">{s.title}</h3>
            <p className="mt-2 text-[15px] leading-relaxed text-fog">{s.text}</p>
          </li>
        ))}
      </ol>
    </section>
  );
}

const CATEGORIES = [...new Set(catalog.apps.map((a) => a.category))];

export function AppCatalog() {
  return (
    <section id="apps" className="page mt-32 sm:mt-40" aria-labelledby="apps-title">
      <div className="reveal grid gap-6 lg:grid-cols-12">
        <div className="lg:col-span-7">
          <p className="eyebrow">Apps</p>
          <h2 id="apps-title" className="mt-4 text-[36px] leading-[1.05] tracking-display sm:text-[48px]">
            {catalog.apps.length} apps ONE knows by name.
          </h2>
        </div>
        <p className="text-[16px] leading-relaxed text-fog lg:col-span-5 lg:self-end">
          ONE finds them on your PC and offers them in Downloads. Any other program works too: just pick its .exe.
          <span className="mt-3 flex items-start gap-1.5 text-[13px] text-fog">
            <ArrowUpRight size={13} className="mt-[3px] shrink-0" aria-hidden="true" /> = website or web service, ONE opens it in your browser
          </span>
        </p>
      </div>
      <div className="reveal mt-14 grid gap-x-12 gap-y-10 border-t border-graphite pt-10 md:grid-cols-2">
        {CATEGORIES.map((cat) => {
          const apps = catalog.apps.filter((a) => a.category === cat);
          return (
            <div key={cat}>
              <h3 className="flex items-baseline justify-between text-[15px] font-medium text-paper">
                {cat}
                <span className="font-mono text-[12px] font-normal text-fog">{apps.length}</span>
              </h3>
              <ul className="mt-3 flex flex-wrap gap-1.5">
                {apps.map((a) => (
                  <li key={a.id} className="chip gap-1.5 pl-1.5" title={a.description}>
                    <AppLogo id={a.id} name={a.name} size={16} />
                    {a.name}
                    {a.kind === "web" && (
                      <>
                        <ArrowUpRight size={12} className="text-fog" aria-hidden="true" />
                        <span className="sr-only">(website)</span>
                      </>
                    )}
                  </li>
                ))}
              </ul>
            </div>
          );
        })}
      </div>
    </section>
  );
}

const FAQ: { q: string; a: React.ReactNode }[] = [
  {
    q: "Is ONE free?",
    a: "Yes. ONE is free to download and use, with no account, no ads and no tracking.",
  },
  {
    q: "Is ONE open source?",
    a: (
      <>
        Yes, under the GPL-3.0. The full code is{" "}
        <a className="text-mist underline decoration-smoke underline-offset-4 hover:text-paper" href={REPO_URL}>
          on GitHub
        </a>
        , so anyone can check what ONE does on your PC and build it themselves.
      </>
    ),
  },
  {
    q: "My browser or Windows warns about ONE-Setup.exe. Is that normal?",
    a: (
      <>
        Yes. ONE isn't code-signed yet, so new programs like it get a warning. If your browser says the file isn't commonly
        downloaded, choose <b className="font-medium text-mist">Keep</b>. If Windows shows “Windows protected your PC”, click{" "}
        <b className="font-medium text-mist">More info</b>, then <b className="font-medium text-mist">Run anyway</b>.
        The setup always comes straight from{" "}
        <a className="text-mist underline decoration-smoke underline-offset-4 hover:text-paper" href={RELEASES_URL}>
          ONE's releases on GitHub
        </a>
        .
      </>
    ),
  },
  {
    q: "What do I need?",
    a: "Windows 10 or 11, 64-bit. ONE uses the .NET 8 Desktop Runtime and Microsoft Edge WebView2. If either is missing, the setup downloads it from Microsoft for you, and Windows may ask you to allow that install.",
  },
  {
    q: "Will ONE slow down my sim?",
    a: "You won't notice it. ONE looks at the list of running programs every 2 seconds and only measures CPU and RAM while its window is open. The animated background stands still while a sim runs.",
  },
  {
    q: "Does ONE change my game files?",
    a: "No. ONE only starts and closes programs, just like you would by hand. It doesn't modify game files and doesn't hook into your sim.",
  },
  {
    q: "Can I add apps that aren't in the list?",
    a: "Yes. Add any program by picking its .exe, with its own start delay. Games ONE doesn't know can be added as your own sims.",
  },
  {
    q: "How do updates work?",
    a: "ONE checks for a new version when it starts and every 6 hours. You decide when to install: one click, and ONE restarts on the new version with your settings intact. You can turn the check off in Settings.",
  },
  {
    q: "Where are my settings, and how do I uninstall ONE?",
    a: (
      <>
        Settings, play time and the log are stored in <code className="font-mono text-[14px] text-mist">%APPDATA%\ONE</code>.
        Uninstall ONE like any other program in Windows Settings → Apps.
      </>
    ),
  },
  {
    q: "Who made ONE?",
    a: "An independent sim racer. ONE was built with the help of AI: its code was written together with Claude, an AI assistant by Anthropic, and tested on a real sim racing PC.",
  },
  {
    q: "Is ONE affiliated with iRacing, Garage 61 or the other apps?",
    a: "No. ONE is an independent project and simply starts and closes the programs you already have. All product names belong to their owners.",
  },
];

export function Faq() {
  return (
    <section id="faq" className="page mt-32 sm:mt-40" aria-labelledby="faq-title">
      <div className="grid gap-10 lg:grid-cols-12">
        <div className="reveal lg:col-span-4">
          <p className="eyebrow">FAQ</p>
          <h2 id="faq-title" className="mt-4 text-[36px] leading-[1.05] tracking-display sm:text-[48px]">
            Questions, answered.
          </h2>
        </div>
        <div className="reveal border-t border-graphite lg:col-span-8">
          {FAQ.map((f) => (
            <details key={f.q} className="group border-b border-graphite">
              <summary className="flex cursor-pointer items-center justify-between gap-6 py-5 text-[16px] text-paper transition-colors hover:text-lime">
                {f.q}
                <Plus size={18} className="faq-icon shrink-0 text-fog transition-transform duration-200" />
              </summary>
              <div className="max-w-[640px] pb-6 text-[15px] leading-relaxed text-fog">{f.a}</div>
            </details>
          ))}
        </div>
      </div>
    </section>
  );
}

export function FinalCta({ release }: { release: Release }) {
  return (
    <section className="page mt-32 sm:mt-40">
      <div className="reveal relative overflow-hidden rounded-xl bg-carbon px-6 py-16 text-center shadow-hairline sm:px-12 sm:py-24">
        <div
          className="pointer-events-none absolute inset-x-0 bottom-0 h-1/2 opacity-[0.06]"
          style={{ background: "linear-gradient(180deg, rgba(15,16,17,0), rgb(208,214,224))" }}
          aria-hidden="true"
        />
        <div className="relative">
          <div className="flex justify-center">
            <Logo size={56} />
          </div>
          <h2 className="mx-auto mt-8 max-w-[16ch] text-[36px] leading-[1.05] tracking-display sm:text-[52px]">
            Your next race starts with ONE.
          </h2>
          <p className="mx-auto mt-5 max-w-[480px] text-[16px] text-fog">
            Free, about 1 MB and set up in a minute.
          </p>
          <div className="mt-9 flex justify-center">
            <DownloadButton release={release} large />
          </div>
          <ReleaseLine release={release} center className="mt-5" />
          <p className="mt-2 text-[13px] text-fog">
            Released {formatDate(release.published)} ·{" "}
            <a href={`${RELEASES_URL}/latest`} className="underline decoration-smoke underline-offset-4 hover:text-mist">
              What's new
            </a>
          </p>
        </div>
      </div>
    </section>
  );
}

export function Footer({ release }: { release: Release }) {
  return (
    <footer className="page mt-24 text-[13px] text-fog">
      <div className="flex flex-col gap-8 border-t border-graphite pt-12 sm:flex-row sm:items-start sm:justify-between">
        <div>
          <a href="#top" className="flex items-center gap-2.5 text-[15px] font-medium text-paper">
            <Logo size={22} lines={false} />
            ONE
          </a>
          <p className="mt-3 max-w-[300px]">The free sim racing app launcher for Windows.</p>
        </div>
        <ul className="grid grid-cols-2 gap-x-10 gap-y-2.5">
          <li><a className="hover:text-paper" href={release.url} data-download>Download</a></li>
          <li><a className="hover:text-paper" href={RELEASES_URL}>Release notes</a></li>
          <li><a className="hover:text-paper" href={`${REPO_URL}/issues`}>Report a problem</a></li>
          <li>
            <a className="inline-flex items-center gap-1.5 hover:text-paper" href={REPO_URL}>
              <GitHubMark className="h-3.5 w-3.5" /> GitHub
            </a>
          </li>
          <li><a className="hover:text-paper" href="./privacy.html">Privacy</a></li>
          <li><a className="hover:text-paper" href={`${REPO_URL}/blob/main/LICENSE`}>License (GPL-3.0)</a></li>
        </ul>
      </div>
      <p className="mb-12 mt-10 max-w-[820px] text-[12px] leading-relaxed text-fog">
        ONE is an independent project and not affiliated with or endorsed by any of the sims, apps or hardware makers named on
        this page. All product names, logos and trademarks belong to their respective owners. This site uses no cookies and no
        tracking. It is hosted on GitHub Pages and asks GitHub for the number of the latest version.
      </p>
    </footer>
  );
}
