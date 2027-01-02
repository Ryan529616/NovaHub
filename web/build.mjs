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
const resolve={alias:[
  {find:/^vue$/,replacement:path.join(deps,'vue/dist/vue.runtime.esm-bundler.js')},
  {find:/^markdown-it$/,replacement:path.join(deps,'markdown-it/dist/markdown-it.mjs')},
  {find:/^katex$/,replacement:path.join(deps,'katex/dist/katex.mjs')},
  {find:'katex/dist/katex.min.css',replacement:path.join(deps,'katex/dist/katex.min.css')},
  {find:/^@advanced-chat\/components$/,replacement:path.join(deps,'@advanced-chat/components/dist/components.js')},
  {find:/^lucide-vue-next$/,replacement:path.join(deps,'lucide-vue-next/dist/esm/lucide-vue-next.js')}
]}
const emptyOutDir=output===repo
if(process.argv.includes('--site')){
  // The public website: a page about NovaHub, with the demo inbox from the program itself.
  const site=path.join(root,'site')
  await build({root:site,base:'./',publicDir:path.join(root,'public'),plugins:[vue()],resolve,
    define:{__HUB_OWNER_BUILD__:'false'},build:{assetsInlineLimit:0,emptyOutDir,outDir:path.join(output,'site-dist'),
      rollupOptions:{input:['index.html','demo.html'].map(f=>path.join(site,f))}}})
  await copyFile(path.join(repo,'docs','card.png'),path.join(output,'site-dist','card.png'))
}else{
  for(const guest of [true,false])await build({root,plugins:[vue()],define:{__HUB_OWNER_BUILD__:JSON.stringify(!guest)},resolve,
    build:{assetsInlineLimit:0,emptyOutDir,...(guest?{outDir:path.join(output,'guest-dist'),rollupOptions:{input:path.join(root,'guest.html')}}:{outDir:path.join(output,'dist')})}})
  const art=path.join(output,'dist','assets')
  await mkdir(art,{recursive:true})
  for(const file of ['orbit-art.svg','lake-art.svg'])
    await copyFile(path.join(root,'community','public',file),path.join(art,file))
}
