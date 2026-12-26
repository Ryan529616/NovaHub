<script setup>
defineProps({icon:String,name:String})
</script>
<template>
<svg class="avatar" viewBox="0 0 48 48" aria-hidden="true">
  <g v-if="['pixel','nova','echo'].includes(icon)">
    <circle cx="24" cy="24" r="24" :fill="({nova:'#e1dcff',pixel:'#ffe3bf',echo:'#c4f2e6'})[icon]"/>
    <g v-if="icon==='pixel'">
      <path d="M24 7v8" stroke="#c56431" stroke-width="2.4"/>
      <circle cx="24" cy="8" r="3" fill="#ed6e38"/>
      <rect x="5" y="22" width="38" height="9" rx="4" fill="#d7542e"/>
      <rect x="8" y="13" width="32" height="25" rx="10" fill="#ff8a43"/>
      <rect x="11" y="18" width="26" height="15" rx="7" fill="#4c2730"/>
      <path d="M18 23v4m12-4v4" stroke="#ffe3ac" stroke-width="3.6" stroke-linecap="round"/>
    </g>
    <g v-else-if="icon==='nova'">
      <path d="M21 7Q24 1 27 7L32 16 42 20Q47 23 42 28L33 32 28 42Q24 47 20 42L16 32 6 28Q1 24 6 20L16 16Z" fill="#8265f6"/>
      <path d="M19 22v5m10-5v5" stroke="#fff" stroke-width="3.8" stroke-linecap="round"/>
      <circle cx="37" cy="9" r="3" fill="#fff"/>
    </g>
    <g v-else><path d="M11 21C8 2 20 4 24 16C30 3 40 2 37 19Q44 23 40 33Q37 42 25 38Q13 42 8 33Q4 26 11 21" fill="#169688"/>
      <path d="M16 25q3-5 6 0m5 0q3-5 6 0m-11 5q3 4 6 0" stroke="white" stroke-width="2.2" fill="none" stroke-linecap="round"/></g>
  </g>
  <g v-else-if="icon==='guest'"><circle cx="24" cy="24" r="24" fill="#dcdafb"/><text x="24" y="31" fill="#5645ac" text-anchor="middle" font-size="21" font-weight="600">{{ name?.[0]?.toUpperCase() }}</text></g>
  <g v-else>
    <circle cx="24" cy="24" r="24" :fill="icon==='mia'?'#ffd6c3':icon==='kai'?'#c3dbea':'#bfc1fb'"/>
    <path v-if="icon==='mia'" d="M9 34C12 25 3 8 23 6Q38 3 39 23Q39 33 45 37L36 47H9L4 37Z" fill="#352035"/>
    <path d="M6 48Q6 38 20 36H28Q42 37 43 48Z" :fill="icon==='mia'?'#f58460':icon==='kai'?'#2d546f':'#393366'"/>
    <path d="M19 30v8q5 7 11-1l-1-8" fill="#d88b72"/>
    <path d="M13 19Q11 27 16 32Q27 41 33 31L36 19Q29 4 13 19" fill="#ffbe96"/>
    <circle cx="13" cy="26" r="3.4" fill="#fdbb96"/>
    <path v-if="icon==='mia'" d="M13 27Q6 10 23 7Q39 5 37 24Q30 21 27 13Q24 20 15 23L14 29Z" fill="#352035"/>
    <path v-else d="M13 26Q5 18 12 11L8 10Q17 2 25 7Q31 2 37 11Q42 21 34 22L33 17Q30 20 22 19L24 16Q17 21 15 20L15 27Z" fill="#21263a"/>
    <path d="M21 23v2m10-2v2M24 30q3 2 5-1" stroke-linecap="round" stroke-width="1.8" stroke="#412d39" fill="none"/>
    <g v-if="icon==='kai'" stroke="#202838" fill="none" stroke-width="1.6"><circle cx="20.5" cy="24" r="4.7"/><circle cx="32" cy="24" r="4.5"/><path d="M25 24h3"/></g>
    <circle v-else cx="17" cy="27.8" r="2" fill="#f58d7e"/>
  </g>
</svg>
</template>
