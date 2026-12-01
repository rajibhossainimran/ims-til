import type { ApiError } from '@/shared/api/client'

const MAX_SIDE = 800
const MAX_SOURCE_MB = 20

/** Shrinks a photo before upload. Re-encoding also drops hidden data such as the place it was taken. */
export async function fitPhoto(file: File): Promise<Blob> {
  const fail = (message: string): never => { throw { message } satisfies ApiError }
  if (file.size > MAX_SOURCE_MB * 1024 * 1024) fail(`Choose a photo smaller than ${MAX_SOURCE_MB} MB.`)
  const image = await createImageBitmap(file, { imageOrientation: 'from-image' })
    .catch(() => fail('This file is not a photo that can be opened. Use JPG, PNG or WebP.'))

  const scale = Math.min(1, MAX_SIDE / Math.max(image.width, image.height))
  const canvas = document.createElement('canvas')
  canvas.width = Math.max(1, Math.round(image.width * scale))
  canvas.height = Math.max(1, Math.round(image.height * scale))
  const context = canvas.getContext('2d')!
  context.fillStyle = '#fff' // JPEG has no transparency
  context.fillRect(0, 0, canvas.width, canvas.height)
  context.drawImage(image, 0, 0, canvas.width, canvas.height)
  image.close()
  const blob = await new Promise<Blob | null>((resolve) => canvas.toBlob(resolve, 'image/jpeg', 0.88))
  return blob ?? fail('The photo could not be prepared. Please try another one.')
}

export const toDataUrl = (blob: Blob) => new Promise<string>((resolve, reject) => {
  const reader = new FileReader()
  reader.onload = () => resolve(reader.result as string)
  reader.onerror = () => reject(reader.error)
  reader.readAsDataURL(blob)
})
