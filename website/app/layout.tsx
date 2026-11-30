import type { Metadata, Viewport } from 'next'
import { Hanken_Grotesk, JetBrains_Mono } from 'next/font/google'
import { TopBar } from '@/components/site/top-bar'
import { SiteFooter } from '@/components/site/site-footer'
import { getSearchIndex } from '@/lib/content'
import { asset } from '@/lib/site'
import './globals.css'

const hanken = Hanken_Grotesk({ subsets: ['latin'], variable: '--font-hanken' })
const jetbrains = JetBrains_Mono({ subsets: ['latin'], variable: '--font-jetbrains' })

export const metadata: Metadata = {
  title: {
    default: 'A2UI for .NET',
    template: '%s | A2UI for .NET',
  },
  description:
    'Documentation for the community A2UI 1.0 SDK for .NET: A2UI.Core and A2UI.Agent packages, quickstarts, samples and compatibility results.',
  icons: { icon: asset('/logo.svg') },
}

export const viewport: Viewport = {
  themeColor: [
    { media: '(prefers-color-scheme: light)', color: '#faf8f3' },
    { media: '(prefers-color-scheme: dark)', color: '#0d0d11' },
  ],
}

const THEME_SCRIPT = `(function(){try{var t=localStorage.getItem('theme');var d=t?t==='dark':matchMedia('(prefers-color-scheme: dark)').matches;document.documentElement.classList.toggle('dark',d)}catch(e){}})()`

export default function RootLayout({ children }: { children: React.ReactNode }) {
  const index = getSearchIndex()
  return (
    <html lang="en" className={`${hanken.variable} ${jetbrains.variable} bg-background`} suppressHydrationWarning>
      <head>
        <script dangerouslySetInnerHTML={{ __html: THEME_SCRIPT }} />
      </head>
      <body className="min-h-dvh font-sans antialiased">
        <a
          href="#main"
          className="sr-only z-50 rounded-md bg-primary px-4 py-2 text-primary-foreground focus:not-sr-only focus:fixed focus:top-3 focus:left-3"
        >
          Skip to content
        </a>
        <TopBar index={index} />
        {children}
        <SiteFooter />
      </body>
    </html>
  )
}
