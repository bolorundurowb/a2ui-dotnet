// The site is exported statically and served from https://<owner>.github.io/a2ui-dotnet/.
// The base path only applies to production builds so the dev preview keeps working at "/".
const basePath = process.env.NODE_ENV === 'production' ? '/a2ui-dotnet' : ''

/** @type {import('next').NextConfig} */
const nextConfig = {
  output: 'export',
  basePath,
  trailingSlash: true,
  images: {
    unoptimized: true,
  },
  env: {
    NEXT_PUBLIC_BASE_PATH: basePath,
  },
}

export default nextConfig
