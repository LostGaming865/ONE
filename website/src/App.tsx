import { useRelease } from "@/lib/release";
import { useReveal } from "@/lib/reveal";
import { Hero, Nav, SimStrip } from "@/sections/top";
import { Features } from "@/sections/features";
import { AppCatalog, Faq, FinalCta, Footer, HowItWorks } from "@/sections/bottom";

export default function App() {
  const release = useRelease();
  useReveal();
  return (
    <>
      <a href="#features" className="sr-only focus:not-sr-only focus:fixed focus:left-4 focus:top-4 focus:z-[60] focus:rounded-md focus:bg-paper focus:px-3 focus:py-2 focus:text-void">
        Skip to content
      </a>
      <Nav release={release} />
      <main>
        <Hero release={release} />
        <SimStrip />
        <Features />
        <HowItWorks />
        <AppCatalog />
        <Faq />
        <FinalCta release={release} />
      </main>
      <Footer release={release} />
    </>
  );
}
