'use client'

import { Dialog } from '@base-ui/react/dialog'
import { Menu, X } from 'lucide-react'
import Link from 'next/link'
import { usePathname } from 'next/navigation'
import { useState } from 'react'
import type { SearchEntry } from '@/lib/content'
import { REPO_URL } from '@/lib/site'
import { DocsNav } from './docs-nav'
import { Logo } from './logo'
import { SearchDialog } from './search-dialog'
import { ThemeToggle } from './theme-toggle'

const LINKS = [
  { href: '/docs/', label: 'Docs' },
  { href: '/compatibility/', label: 'Compatibility' },
]

export function TopBar({ index }: { index: SearchEntry[] }) {
  const pathname = usePathname() ?? '/'
  const [menuOpen, setMenuOpen] = useState(false)

  return (
    <header className="sticky top-0 z-40 border-b bg-background/95 backdrop-blur">
      <div className="mx-auto flex h-14 max-w-[90rem] items-center gap-3 px-4 sm:px-6">
        <Dialog.Root open={menuOpen} onOpenChange={setMenuOpen}>
          <Dialog.Trigger className="inline-flex size-9 items-center justify-center rounded-md text-muted-foreground hover:bg-muted hover:text-foreground lg:hidden">
            <Menu className="size-5" aria-hidden />
            <span className="sr-only">Open navigation</span>
          </Dialog.Trigger>
          <Dialog.Portal>
            <Dialog.Backdrop className="fixed inset-0 z-50 bg-foreground/30 transition-opacity data-[ending-style]:opacity-0 data-[starting-style]:opacity-0" />
            <Dialog.Popup className="fixed inset-y-0 left-0 z-50 flex w-[min(20rem,85vw)] flex-col border-r bg-background transition-transform data-[ending-style]:-translate-x-full data-[starting-style]:-translate-x-full">
              <div className="flex h-14 items-center justify-between border-b px-4">
                <Dialog.Title className="text-sm font-semibold">Navigation</Dialog.Title>
                <Dialog.Close className="inline-flex size-9 items-center justify-center rounded-md text-muted-foreground hover:bg-muted">
                  <X className="size-5" aria-hidden />
                  <span className="sr-only">Close navigation</span>
                </Dialog.Close>
              </div>
              <div className="flex-1 overflow-y-auto p-4">
                <ul className="mb-7 flex flex-col gap-0.5 border-b pb-5 text-sm">
                  <li>
                    <Link href="/" onClick={() => setMenuOpen(false)} className="block rounded-md px-3 py-1.5 hover:bg-muted">
                      Home
                    </Link>
                  </li>
                  <li>
                    <a href={REPO_URL} target="_blank" rel="noreferrer noopener" className="block rounded-md px-3 py-1.5 hover:bg-muted">
                      GitHub<span className="sr-only"> (opens in a new tab)</span>
                    </a>
                  </li>
                </ul>
                <DocsNav onNavigate={() => setMenuOpen(false)} />
              </div>
            </Dialog.Popup>
          </Dialog.Portal>
        </Dialog.Root>

        <Logo />

        <nav aria-label="Primary" className="ml-6 hidden items-center gap-1 md:flex">
          {LINKS.map((link) => {
            const active = pathname.startsWith(link.href)
            return (
              <Link
                key={link.href}
                href={link.href}
                aria-current={active ? 'page' : undefined}
                className={`rounded-md px-3 py-1.5 text-sm transition-colors ${
                  active ? 'font-semibold text-foreground' : 'text-muted-foreground hover:text-foreground'
                }`}
              >
                {link.label}
              </Link>
            )
          })}
          <a
            href={REPO_URL}
            target="_blank"
            rel="noreferrer noopener"
            className="rounded-md px-3 py-1.5 text-sm text-muted-foreground transition-colors hover:text-foreground"
          >
            GitHub<span className="sr-only"> (opens in a new tab)</span>
          </a>
        </nav>

        <div className="ml-auto flex items-center gap-1.5">
          <SearchDialog index={index} />
          <ThemeToggle />
        </div>
      </div>
    </header>
  )
}
