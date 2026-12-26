<script setup>
import {watch} from 'vue'
import {channelModes} from './daily'
const mode=defineModel({type:String,required:true})
const limit=defineModel('limit',{type:Number,required:true})
watch(mode,value=>{if(value==='passive')limit.value=1})
</script>
<template>
  <fieldset class="channel-mode">
    <legend>參與模式</legend>
    <div class="segments">
      <label v-for="(m,id) in channelModes" :key="id" :class="{chosen:id===mode}">
        <input type="radio" name="participation" :value="id" v-model="mode">{{m.title}}
      </label>
    </div>
    <p>{{channelModes[mode].detail}}</p>
    <div v-if="mode!=='passive'" class="rounds">
      <label>
        <span class="switch"><input type="checkbox" role="switch" :checked="limit>1" @change="limit=$event.target.checked?2:1"><i></i></span>
        交叉討論
      </label>
      <select v-if="limit>1" v-model.number="limit" aria-label="最多幾輪（含第一輪）">
        <option v-for="n in [2,3,4,5]" :value="n" :key="n">最多 {{n}} 輪</option>
      </select>
      <small v-else>每篇只問一輪</small>
    </div>
    <p v-if="mode!=='passive'&&limit>1">先各自回答，再互相審閱。每一輪都可能用到額度。</p>
  </fieldset>
</template>
<style scoped>
.channel-mode{margin:16px 0 0;border:0;padding:0;min-width:0}
.channel-mode legend{padding:0;margin:0 0 7px;font-size:13px;color:var(--muted)}
.channel-mode .segments{display:grid;grid-template-columns:repeat(4,minmax(0,1fr));gap:3px;padding:3px;border-radius:11px;background:var(--input)}
.channel-mode .segments label{position:relative;display:grid;place-items:center;height:34px;border-radius:8px;font-size:13.5px;color:var(--muted);white-space:nowrap;cursor:pointer}
.channel-mode .segments label:hover{color:var(--ink)}
.channel-mode .segments .chosen{background:var(--paper);color:var(--ink);font-weight:600;box-shadow:0 1px 3px #0003}
.channel-mode label:has(:focus-visible){outline:2px solid var(--focus);outline-offset:1px}
.channel-mode label input[type]{position:absolute;display:block;opacity:0;width:1px;min-width:1px;height:1px;margin:0;padding:0;border:0}
.channel-mode p{margin:8px 2px 0;font-size:13px;line-height:1.5}
.rounds{display:flex;align-items:center;justify-content:space-between;min-height:36px;margin-top:10px}
.rounds label{display:flex;align-items:center;gap:10px;font-size:14px;color:var(--ink);cursor:pointer}
.rounds select{width:auto;height:34px;margin:0;padding:0 10px}
.rounds small{font-size:13px;color:var(--muted)}
.switch{position:relative;display:block;width:34px;height:20px}
.switch i{position:absolute;inset:0;border-radius:10px;background:var(--border);transition:background .14s}
.switch i::after{content:"";position:absolute;top:2px;left:2px;width:16px;height:16px;border-radius:50%;background:#fff;transition:transform .14s}
.switch :checked+i{background:var(--action)}
.switch :checked+i::after{transform:translateX(14px)}
</style>
