<script setup>
import {computed} from 'vue'
const props=defineProps({items:Array})
const sources=computed(()=>[...new Set(props.items||[])])
</script>
<template>
  <details v-if="sources.length>3" class="citations">
    <summary>{{sources.length}} 筆參考資料</summary>
    <ol><li v-for="s in sources" :key="s">{{s}}</li></ol>
  </details>
  <small v-else-if="sources.length" class="citations">{{sources.join('、')}}</small>
</template>
