const MESSAGE = `{
  "version": "1.0",
  "createSurface": {
    "surfaceId": "booking",
    "catalogId": "https://a2ui.org/specification/v1_0/catalogs/basic/catalog.json",
    "dataModel": { "date": "" },
    "components": [
      { "id": "root", "component": "Column", "children": ["title", "date", "go"] },
      { "id": "title", "component": "Text", "text": "Book an appointment" },
      { "id": "date", "component": "TextField",
        "label": "Date", "value": { "@path": "/date" } },
      { "id": "go", "component": "Button",
        "child": "label", "action": { "event": { "name": "submit" } } },
      { "id": "label", "component": "Text", "text": "Submit" }
    ]
  }
}`

/** Static illustration: the message an agent sends, and the surface a renderer builds from it. */
export function SurfaceDemo() {
  return (
    <figure className="grid gap-3 sm:grid-cols-2 lg:grid-cols-1" aria-label="An agent message and the surface it produces">
      <div className="overflow-hidden rounded-xl border bg-code">
        <figcaption className="border-b px-4 py-2 font-mono text-xs text-muted-foreground">
          Agent sends
        </figcaption>
        <pre className="overflow-x-auto p-4 font-mono text-[0.75rem] leading-relaxed" tabIndex={0}>
          <code>{MESSAGE}</code>
        </pre>
      </div>
      <div className="rounded-xl border bg-card p-5" aria-hidden>
        <p className="font-mono text-xs text-muted-foreground">Renderer shows</p>
        <div className="mt-3 rounded-lg border bg-background p-4">
          <p className="text-sm font-semibold">Book an appointment</p>
          <div className="mt-3 rounded-md border bg-card px-3 py-2 text-sm text-muted-foreground">Date</div>
          <div className="mt-3 inline-flex h-9 items-center rounded-md bg-primary px-4 text-sm font-semibold text-primary-foreground">
            Submit
          </div>
        </div>
      </div>
    </figure>
  )
}
