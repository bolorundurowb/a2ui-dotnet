'use client'

import { Dialog } from '@base-ui/react/dialog'
import { CornerDownLeft, Search } from 'lucide-react'
import { useRouter } from 'next/navigation'
import { useEffect, useMemo, useRef, useState } from 'react'
import type { SearchEntry } from '@/lib/content'

function score(entry: SearchEntry, terms: string[]) {
  const title = entry.title.toLowerCase()
  const section = (entry.section ?? '').toLowerCase()
  const text = entry.text.toLowerCase()
  let total = 0
  for (const term of terms) {
    if (section.includes(term)) total += 6
    else if (title.includes(term)) total += 4
    else if (text.includes(term)) total += 1
    else return 0
  }
  return total
}

export function SearchDialog({ index }: { index: SearchEntry[] }) {
  const router = useRouter()
  const [open, setOpen] = useState(false)
  const [query, setQuery] = useState('')
  const [active, setActive] = useState(0)
  const listRef = useRef<HTMLUListElement>(null)

  useEffect(() => {
    function onKey(event: KeyboardEvent) {
      if ((event.metaKey || event.ctrlKey) && event.key.toLowerCase() === 'k') {
        event.preventDefault()
        setOpen((value) => !value)
      }
    }
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [])

  const results = useMemo(() => {
    const terms = query.toLowerCase().split(/\s+/).filter(Boolean)
    if (terms.length === 0) return index.filter((entry) => !entry.section).slice(0, 8)
    return index
      .map((entry) => ({ entry, value: score(entry, terms) }))
      .filter((item) => item.value > 0)
      .sort((a, b) => b.value - a.value)
      .slice(0, 8)
      .map((item) => item.entry)
  }, [index, query])

  useEffect(() => {
    listRef.current?.children[active]?.scrollIntoView({ block: 'nearest' })
  }, [active])

  function go(entry: SearchEntry) {
    setOpen(false)
    router.push(entry.href)
  }

  function onKeyDown(event: React.KeyboardEvent) {
    if (event.key === 'ArrowDown') {
      event.preventDefault()
      setActive((value) => Math.min(value + 1, results.length - 1))
    } else if (event.key === 'ArrowUp') {
      event.preventDefault()
      setActive((value) => Math.max(value - 1, 0))
    } else if (event.key === 'Enter' && !event.nativeEvent.isComposing && event.nativeEvent.keyCode !== 229) {
      const entry = results[active]
      if (entry) {
        event.preventDefault()
        go(entry)
      }
    }
  }

  return (
    <Dialog.Root
      open={open}
      onOpenChange={(value) => {
        setOpen(value)
        if (!value) {
          setQuery('')
          setActive(0)
        }
      }}
    >
      <Dialog.Trigger className="inline-flex h-9 items-center gap-2 rounded-md border bg-card px-3 text-sm text-muted-foreground transition-colors hover:text-foreground md:w-56">
        <Search className="size-4" aria-hidden />
        <span className="hidden flex-1 text-left md:inline">Search docs</span>
        <span className="sr-only md:hidden">Search docs</span>
        <kbd className="hidden rounded border bg-muted px-1.5 font-mono text-[0.6875rem] md:inline">Ctrl K</kbd>
      </Dialog.Trigger>
      <Dialog.Portal>
        <Dialog.Backdrop className="fixed inset-0 z-50 bg-foreground/30 backdrop-blur-[2px] transition-opacity data-[ending-style]:opacity-0 data-[starting-style]:opacity-0" />
        <Dialog.Popup
          onKeyDown={onKeyDown}
          className="fixed top-[10vh] left-1/2 z-50 w-[min(36rem,calc(100vw-2rem))] -translate-x-1/2 overflow-hidden rounded-xl border bg-card shadow-2xl transition-opacity data-[ending-style]:opacity-0 data-[starting-style]:opacity-0"
        >
          <Dialog.Title className="sr-only">Search documentation</Dialog.Title>
          <div className="flex items-center gap-3 border-b px-4">
            <Search className="size-4 text-muted-foreground" aria-hidden />
            <input
              autoFocus
              value={query}
              onChange={(event) => {
                setQuery(event.target.value)
                setActive(0)
              }}
              placeholder="Search guides and sections"
              aria-label="Search the documentation"
              role="combobox"
              aria-expanded
              aria-controls="search-results"
              className="h-12 w-full bg-transparent text-base outline-none placeholder:text-muted-foreground"
            />
          </div>
          {results.length === 0 ? (
            <p className="px-4 py-8 text-center text-sm text-muted-foreground">No results for “{query}”.</p>
          ) : (
            <ul id="search-results" role="listbox" ref={listRef} className="max-h-[22rem] overflow-y-auto p-2">
              {results.map((entry, i) => (
                <li
                  key={entry.href}
                  role="option"
                  aria-selected={i === active}
                  onMouseMove={() => setActive(i)}
                  onClick={() => go(entry)}
                  className={`flex cursor-pointer items-start justify-between gap-3 rounded-md px-3 py-2.5 ${
                    i === active ? 'bg-accent-soft' : ''
                  }`}
                >
                  <div className="min-w-0">
                    <p className="truncate text-sm font-semibold">{entry.section ?? entry.title}</p>
                    <p className="truncate text-xs text-muted-foreground">
                      {entry.section ? entry.title : entry.text}
                    </p>
                  </div>
                  {i === active && <CornerDownLeft className="mt-0.5 size-4 shrink-0 text-primary" aria-hidden />}
                </li>
              ))}
            </ul>
          )}
        </Dialog.Popup>
      </Dialog.Portal>
    </Dialog.Root>
  )
}
