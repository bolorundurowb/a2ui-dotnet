import Link from 'next/link'
import { asset } from '@/lib/site'

export function Logo() {
  return (
    <Link href="/" className="flex items-center gap-2.5 font-semibold tracking-tight" aria-label="A2UI for .NET home">
      {/* eslint-disable-next-line @next/next/no-img-element */}
      <img src={asset('/logo.svg')} alt="" width={28} height={28} className="size-7" />
      <span className="text-[0.9375rem]">
        A2UI <span className="font-normal text-muted-foreground">for .NET</span>
      </span>
    </Link>
  )
}
