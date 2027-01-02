<script setup>
defineProps({site:String})
</script>
<template>
 <svg v-if="site==='discord'" viewBox="0 0 32 32" aria-hidden="true">
  <rect width="32" height="32" rx="10" fill="#5865f2"/>
  <path fill="white" d="M11.6 7.7a19 19 0 0 0-5 1.6C4.2 13 3.6 17 4 20.6a19 19 0 0 0 6.4 3.25l1.33-2.02a10 10 0 0 1-2.1-1.06l.55-.43a14.3 14.3 0 0 0 11.64 0l.55.43a10 10 0 0 1-2.1 1.06l1.33 2.02a19 19 0 0 0 6.4-3.25c.4-3.6-.2-7.6-2.6-11.3a19 19 0 0 0-5-1.6l-.7 1.42a17 17 0 0 0-7.4 0Z"/>
  <g fill="#5865f2"><ellipse cx="11.85" cy="16.5" rx="2.05" ry="2.38"/><ellipse cx="20.15" cy="16.5" rx="2.05" ry="2.38"/></g>
 </svg>
 <svg v-else-if="site==='telegram'" viewBox="0 0 32 32" aria-hidden="true">
  <circle cx="16" cy="16" r="16" fill="#259fdd"/>
  <path fill="white" d="M6.1 15.5 24 8.4q1.6-.56 1.28 1.54l-3.1 14q-.34 1.63-2.03.58l-6.28-4.73q-.98-.78.04-1.79l6.66-6.18q.47-.56-.37-.26l-9.19 5.93q-.87.61-2.01.26l-2.93-1q-1.65-.54.03-1.25Z"/>
 </svg>
</template>
