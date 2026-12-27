<script setup>
import {initial} from './organize'
defineProps({page:Object})
</script>
<template>
<!-- A drawing takes the colour of its surroundings, a photo keeps its own. -->
<i v-if="page.icon.startsWith('data:image/svg')" class="page-icon" :style="{'--shape':'url(&quot;'+page.icon.replaceAll('&quot;','%22')+'&quot;)'}" aria-hidden="true"></i>
<img v-else-if="page.icon" class="page-icon" :src="page.icon" alt="">
<i v-else class="page-icon letter" aria-hidden="true">{{initial(page.name)}}</i>
</template>
<style scoped>
.page-icon{display:block;flex:none;width:21px;height:21px;background:currentColor;mask:var(--shape) center/contain no-repeat}
img.page-icon,.letter{background:none;mask:none}
img.page-icon{border-radius:5px;object-fit:contain}
.letter{font:600 16px/21px "Segoe UI","Microsoft JhengHei UI",sans-serif;text-align:center}
</style>
