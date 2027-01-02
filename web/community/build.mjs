import path from 'node:path'
import { pathToFileURL, fileURLToPath } from 'node:url'
const root = fileURLToPath(new URL('.', import.meta.url))
const deps = process.env.HUB_MODULES || path.resolve(root, '../../node_modules')
const load = file => import(pathToFileURL(path.join(deps, file)))
const { build } = await load('vite/dist/node/index.js')
const { default: vue } = await load('@vitejs/plugin-vue/dist/index.js')
await build({
  root, plugins: [vue()],
  resolve: { alias: {
    'vue': path.join(deps, 'vue/dist/vue.runtime.esm-bundler.js'),
    'lucide-vue-next': path.join(deps, 'lucide-vue-next/dist/esm/lucide-vue-next.js')
  }},
  build: { assetsInlineLimit: 0, outDir: process.env.COMMUNITY_BUILD_DIR || path.join(root,'dist') }
})
