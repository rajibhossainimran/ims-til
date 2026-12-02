import { useEffect, useState } from 'react'
import { Download, ExternalLink } from 'lucide-react'
import { toast } from 'sonner'
import { Button } from '@/components/ui/button'
import { Dialog } from '@/components/ui/dialog'
import { Loader } from '@/components/ui/loader'
import { apiClient, type ApiError } from '@/shared/api/client'

/** A stored attachment (read with the session token) or a file chosen but not uploaded yet. */
export type PreviewSource = { name: string; url: string } | { name: string; file: File }

const isImage = (type: string, name: string) => type.startsWith('image/') || /\.(jpe?g|png|webp)$/i.test(name)

/** Opens an attachment inside the page: images as they are, PDFs in the browser's own viewer. */
export function FilePreview({ source, onClose }: { source: PreviewSource; onClose: () => void }) {
  const [blob, setBlob] = useState<Blob | null>('file' in source ? source.file : null)
  const [href, setHref] = useState<string | null>(null)
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    if ('file' in source) return
    let live = true
    apiClient.get<Blob>(source.url, { responseType: 'blob' })
      .then((r) => { if (live) setBlob(r.data) })
      .catch((e: ApiError) => { if (live) setError(e.message) })
    return () => { live = false }
  }, [source])

  // The address lives only while the window is open.
  useEffect(() => {
    if (!blob) return
    const url = URL.createObjectURL(blob)
    setHref(url)
    return () => URL.revokeObjectURL(url)
  }, [blob])

  const image = blob ? isImage(blob.type, source.name) : false
  const download = () => {
    if (!href) return
    Object.assign(document.createElement('a'), { href, download: source.name }).click()
  }
  const newTab = () => { if (href && !window.open(href, '_blank', 'noopener')) toast.error('The browser blocked the new tab.') }

  return (
    <Dialog open wide dismissable onClose={onClose} title={source.name}
      footer={href && <>
        <Button variant="outline" icon={<ExternalLink className="size-4" />} onClick={newTab}>Open in new tab</Button>
        <Button variant="outline" icon={<Download className="size-4" />} onClick={download}>Download</Button>
      </>}>
      {error ? <p role="alert" className="font-medium text-damaged">{error}</p>
        : !href ? <Loader label="Opening file" />
        : image ? <img src={href} alt={source.name} className="mx-auto max-h-[70dvh] max-w-full rounded-lg object-contain" />
        : (
          <>
            <iframe src={`${href}#view=FitH`} title={source.name} className="h-[70dvh] w-full rounded-lg border border-line bg-canvas" />
            <p className="mt-2 text-xs text-muted">Not showing? Use Open in new tab.</p>
          </>
        )}
    </Dialog>
  )
}

const isPdf = (source: PreviewSource) => 'file' in source ? source.file.type === 'application/pdf' || /\.pdf$/i.test(source.name) : /\.pdf$/i.test(source.name)

/**
 * A PDF opens in a new tab, in the browser's own viewer. The tab is opened at the click, before the file is read,
 * because browsers block tabs opened later; it shows a short note until the file arrives.
 */
function openPdf(source: PreviewSource) {
  const tab = window.open('', '_blank')
  if (!tab) {
    toast.error('The browser blocked the new tab. Allow pop-ups for this site and try again.')
    return
  }
  tab.opener = null
  tab.document.title = source.name
  tab.document.body.style.font = '15px sans-serif'
  tab.document.body.textContent = `Opening ${source.name}...`
  const show = (blob: Blob) => {
    const url = URL.createObjectURL(blob.type === 'application/pdf' ? blob : new Blob([blob], { type: 'application/pdf' }))
    tab.location.href = url
    setTimeout(() => URL.revokeObjectURL(url), 10 * 60_000) // the tab keeps its own copy once loaded
  }
  if ('file' in source) show(source.file)
  else apiClient.get<Blob>(source.url, { responseType: 'blob' }).then((r) => show(r.data))
    .catch((e: ApiError) => { tab.close(); toast.error(e.message) })
}

/** Pictures open in a window on the page, PDFs in a new tab. */
export function useFilePreview() {
  const [source, setSource] = useState<PreviewSource | null>(null)
  return {
    open: (next: PreviewSource) => (isPdf(next) ? openPdf(next) : setSource(next)),
    preview: source && <FilePreview key={source.name + ('url' in source ? source.url : source.file.size)} source={source} onClose={() => setSource(null)} />,
  }
}
