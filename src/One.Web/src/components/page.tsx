import type { ReactNode } from "react";

export function PageHeader({ title, description, children, leading }: {
  title: string;
  description?: ReactNode;
  children?: ReactNode;
  leading?: ReactNode;
}) {
  return (
    <div className="flex items-center gap-4">
      {leading}
      <div className="min-w-0 flex-1">
        <h1 className="truncate text-2xl font-medium tracking-[-0.012em] text-paper">{title}</h1>
        {description && <div className="mt-1 text-sm text-fog">{description}</div>}
      </div>
      {children && <div className="flex shrink-0 items-center gap-2">{children}</div>}
    </div>
  );
}

export function Page({ children }: { children: ReactNode }) {
  return <div className="mx-auto flex w-full max-w-5xl flex-col gap-6 px-6 py-8 lg:px-10 lg:py-9">{children}</div>;
}
