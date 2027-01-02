import path from 'node:path'
import {copyFile, mkdir} from 'node:fs/promises'
import {pathToFileURL, fileURLToPath} from 'node:url'
const root=fileURLToPath(new URL('.', import.meta.url))
const repo=path.dirname(path.resolve(root))
const output=process.env.HUB_BUILD_DIR||repo
const deps=path.resolve(process.env.HUB_MODULES||path.join(repo,'node_modules'))
const mod=file=>import(pathToFileURL(path.join(deps,file)))
const {build}=await mod('vite/dist/node/index.js')
const {default:vue}=await mod('@vitejs/plugin-vue/dist/index.js')
for(const guest of [true,false])await build({root,plugins:[vue()],define:{__HUB_OWNER_BUILD__:JSON.stringify(!guest)},resolve:{alias:[
  {find:/^vue$/,replacement:path.join(deps,'vue/dist/vue.runtime.esm-bundler.js')},
  {find:/^markdown-it$/,replacement:path.join(deps,'markdown-it/dist/markdown-it.mjs')},
  {find:/^katex$/,replacement:path.join(deps,'katex/dist/katex.mjs')},
  {find:'katex/dist/katex.min.css',replacement:path.join(deps,'katex/dist/katex.min.css')},
  {find:/^@advanced-chat\/components$/,replacement:path.join(deps,'@advanced-chat/components/dist/components.js')},
  {find:/^lucide-vue-next$/,replacement:path.join(deps,'lucide-vue-next/dist/esm/lucide-vue-next.js')}
]},build:{assetsInlineLimit:0,emptyOutDir:output===repo,...(guest?{outDir:path.join(output,'guest-dist'),rollupOptions:{input:path.join(root,'guest.html')}}:{outDir:path.join(output,'dist')})}})
const art=path.join(output,'dist','assets')
await mkdir(art,{recursive:true})
for(const file of ['orbit-art.svg','lake-art.svg'])
  await copyFile(path.join(root,'community','public',file),path.join(art,file))

