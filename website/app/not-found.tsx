import Link from 'next/link'

export default function NotFound() {
  return (
    <main id="main" className="mx-auto min-h-[60vh] max-w-3xl px-6 py-16">
      <h1 className="text-3xl font-semibold">Page not found</h1>
      <Link href="/docs/" className="mt-5 inline-block font-medium text-primary underline">
        Browse the documentation
      </Link>
    </main>
  )
}
