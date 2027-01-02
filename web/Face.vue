<script setup>
import {computed} from 'vue'
import {faces,picture} from './faces'
import {initial} from './organize'
const props=defineProps({who:String})
const source=computed(()=>picture(props.who))
</script>
<template>
<img v-if="source" :src="source" alt="" draggable="false" :class="['face','photo',who]">
<svg v-else viewBox="0 0 96 96" fill="none" aria-hidden="true" :class="['face',who]">
  <template v-if="who==='dot'">
    <circle cx="48" cy="48" r="47" fill="#d5f6e8"/>
    <path d="M22 51c1-17 11-27 23-28 20-2 32 9 32 28 0 16-13 24-30 24S20 66 22 51Z" fill="#158673"/>
    <ellipse cx="34" cy="33" rx="7" ry="3.3" fill="#4dbaa1" transform="rotate(-35 34 33)"/>
    <circle cx="67" cy="20" r="7" fill="#53c9a5"/>
    <path d="M44 47v6m16-6v6" stroke="#fff" stroke-width="6" stroke-linecap="round"/>
  </template>
  <template v-else-if="who==='duet'">
    <circle cx="48" cy="48" r="47" fill="#ffebdf"/>
    <g stroke="#e97646" stroke-width="14" stroke-linecap="round">
      <path v-for="n in 12" :key="n" :transform="'rotate('+n*30+' 48 48)'" d="M48 45V23"/>
    </g>
    <circle cx="48" cy="48" r="22" fill="#e97646"/>
    <path d="M40 45v6m16-6v6" stroke="white" stroke-width="6" stroke-linecap="round"/>
  </template>
  <template v-else-if="who==='neon'||who==='gemini'">
    <circle cx="48" cy="48" r="47" fill="#dcedff"/>
    <path d="M48 9Q52 44 87 48Q52 52 48 87Q44 52 9 48Q44 44 48 9" fill="#3063d9"/>
    <path d="M72 10Q74 22 86 24Q74 26 72 38Q70 26 58 24Q70 22 72 10" fill="#408880"/>
    <path d="M42 45v6m12-6v6" stroke="white" stroke-width="5" stroke-linecap="round"/>
  </template>
  <template v-else-if="who==='muse'">
    <circle cx="48" cy="48" r="47" fill="#e4e6ff"/>
    <path d="M18 54C16 33 27 19 37 20c7 0 9 8 13 8 6 0 8-10 17-6 11 5 14 30 8 41-7 13-47 19-55 0Z" fill="#6660e9"/>
    <path d="M35 46v6m16-6v6" stroke="white" stroke-width="6" stroke-linecap="round"/>
    <path d="m64 15 3 7 7 3-7 3-3 7-3-7-7-3 7-3z" fill="#fff"/>
  </template>
  <template v-else-if="who==='codex'||who==='claude'">
    <circle cx="48" cy="48" r="47" :fill="who==='codex'?'#d4f3e8':'#ffebdf'"/>
    <path d="M34 31 18 48l16 17M62 31l16 17-16 17M53 24 43 72" stroke-width="7" stroke-linecap="round" stroke-linejoin="round" :stroke="who==='codex'?'#187459':'#c45b26'"/>
  </template>
  <template v-else-if="who!=='me'">
    <circle cx="48" cy="48" r="47" fill="#dbe8ff"/>
    <circle cx="48" cy="35" r="15" fill="#516ba2"/><path d="M20 76a28 24 0 0 1 56 0" fill="#516ba2"/>
  </template>
  <template v-else>
    <circle cx="48" cy="48" r="47" fill="#292b43"/>
    <text x="48" y="49" font-family="'Segoe UI','Microsoft JhengHei UI',sans-serif" font-size="46" font-weight="600" text-anchor="middle" dominant-baseline="central" fill="white">{{initial(faces.name||'我')}}</text>
  </template>
</svg>
</template>
