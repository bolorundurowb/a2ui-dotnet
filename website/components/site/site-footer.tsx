import Link from 'next/link'
import { REPO_URL, asset, blobUrl } from '@/lib/site'

export function SiteFooter() {
  return (
    <footer className="border-t">
      <div className="mx-auto flex max-w-[90rem] flex-col gap-4 px-4 py-8 text-sm text-muted-foreground sm:px-6 md:flex-row md:items-center md:justify-between">
        <p className="max-w-xl text-pretty">
          A2UI for .NET is a community SDK for the A2UI 1.0 protocol. It is not an official A2UI project.
        </p>
        <ul className="flex flex-wrap gap-x-5 gap-y-2">
          <li>
            <Link href="/docs/" className="hover:text-foreground">
              Docs
            </Link>
          </li>
          <li>
            <Link href="/compatibility/" className="hover:text-foreground">
              Compatibility
            </Link>
          </li>
          <li>
            <a href={asset('/api/')} className="hover:text-foreground">API reference</a>
          </li>
          <li>
            <a href={REPO_URL} target="_blank" rel="noreferrer noopener" className="hover:text-foreground">
              Repository<span className="sr-only"> (opens in a new tab)</span>
            </a>
          </li>
          <li>
            <a href={blobUrl('CONTRIBUTING.md')} target="_blank" rel="noreferrer noopener" className="hover:text-foreground">
              Contributing<span className="sr-only"> (opens in a new tab)</span>
            </a>
          </li>
        </ul>
      </div>
    </footer>
  )
}
