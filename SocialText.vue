<script setup>
import {computed} from 'vue'
import {socialRuns} from './socialDisplay'
const props=defineProps({text:{type:String,required:true}})
const runs=computed(()=>socialRuns(props.text))
</script>
<template><template v-for="(run,i) in runs" :key="i"><bdi v-if="run.kind" :class="run.kind">{{run.text}}</bdi><template v-else>{{run.text}}</template></template></template>
<style scoped>
.math-name{display:inline-block;font-family:"Cambria Math","Segoe UI Symbol",math;font-weight:400;font-size:1.09em}
.point{display:inline-block;width:0;font:400 1em/1 "Segoe UI",Arial,sans-serif;direction:ltr;transform:translateX(-.24em)}
.emoji{font-family:"Segoe UI Emoji","Apple Color Emoji","Noto Color Emoji",sans-serif;font-weight:400;font-style:normal}
</style>
