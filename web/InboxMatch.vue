<script setup>
import {computed} from 'vue'
import SocialText from './SocialText.vue'
import {highlightParts} from './inboxSearch'
const props=defineProps({text:String,query:String,snippet:Boolean})
const parts=computed(()=>highlightParts(props.text||'',props.query,props.snippet))
</script>
<template><template v-for="(p,i) in parts" :key="i"><mark v-if="p.match"><SocialText :text="p.text"/></mark><SocialText v-else :text="p.text"/></template></template>
<style scoped>mark{background:color-mix(in srgb,#ffbe3e 41%,transparent);color:inherit;border-radius:3px;box-decoration-break:clone}</style>
