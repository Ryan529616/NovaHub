<script setup>
import {useId} from 'vue'
const id=useId()
const fill=name=>'url(#'+id+name+')'
</script>
<template>
<svg viewBox="0 0 360 132" preserveAspectRatio="xMidYMid slice" aria-hidden="true" class="orbit-sky" xmlns="http://www.w3.org/2000/svg">
  <defs>
    <linearGradient :id="id+'sky'" x2=".25" y2="1">
      <stop stop-color="#201c48"/><stop offset=".49" stop-color="currentColor"/><stop offset=".82" stop-color="#c292e5"/><stop offset="1" stop-color="#ffc0a4"/>
    </linearGradient>
    <linearGradient :id="id+'moon'" x1=".2" x2=".7" y2="1">
      <stop stop-color="#fff3cd"/><stop offset=".34" stop-color="#ffc1a7"/><stop offset=".82" stop-color="#fa858f"/><stop offset="1" stop-color="#cc698f"/>
    </linearGradient>
    <linearGradient :id="id+'ridge'" x2="1" y2=".1">
      <stop stop-color="#3d3278"/><stop offset=".5" stop-color="#8b67b8"/><stop offset="1" stop-color="#53448c"/>
    </linearGradient>
    <clipPath :id="id+'disc'"><circle cx="247" cy="56" r="32"/></clipPath>
  </defs>
  <path d="M0 0H360V132H0z" :fill="fill('sky')"/>
  <g fill="none" stroke="#f2eaff" stroke-width=".7">
    <path d="M-12 103Q70 16 221 -6M29 131Q153 12 392 11" opacity=".24"/>
    <path d="M31 113C162 20 268 10 384 34" opacity=".31" stroke-dasharray="1 5"/>
    <path d="M119 37l43 -24" opacity=".58"/><path d="M115 40l9 -6" stroke-width="1.7"/>
  </g>
  <g fill="#fff7e5">
    <circle v-for="i in 68" :key="i" :cx="(i*137+3*i*i)%360" :cy="(i*23+7*i*i)%96" :r="i%5===0?1:.57" :opacity=".34+(i%6)/10"/>
    <path v-for="(p,i) in [[49,33,1],[91,62,.66],[195,23,.8],[313,64,1],[163,78,.55],[334,19,.52]]" :key="'star'+i" :transform="'translate('+p[0]+' '+p[1]+') scale('+p[2]+')'" d="M0-6Q.6-.6 4.2 0Q.6.6 0 6Q-.6.6-4.2 0Q-.6-.6 0-6"/>
  </g>
  <circle cx="247" cy="56" r="38" fill="#ffe4b3" opacity=".09"/>
  <g transform="rotate(-19 247 56)">
    <ellipse cx="247" cy="56" rx="65" ry="9" stroke="#ffd6bb" fill="none" stroke-width="2" opacity=".72"/>
    <circle cx="247" cy="56" r="32" :fill="fill('moon')"/>
    <g :clip-path="fill('disc')" fill="none" stroke="#fff3cc" opacity=".27">
      <path d="M212 38q38 9 71 1M216 44q30 8 63 1" stroke-width="3"/>
      <path d="M210 51q41 9 71-2M218 74q32 8 57 1" stroke-width="1.5"/>
    </g>
    <path d="M182 56a65 9 0 0 0 130 0" fill="none" stroke="#ffe8c1" stroke-width="3"/>
    <path d="M186 60a63 10 0 0 0 121 0" fill="none" stroke="#ffc6aa" stroke-width="1"/>
  </g>
  <path d="M0 91L30 80 53 87 98 70 142 89 172 85 203 97 216 93 254 102 276 90 298 85 321 72 360 79V132H0Z" :fill="fill('ridge')"/>
  <path d="M0 86 24 89 44 82 64 91 94 96 120 104 151 100 186 112 218 103 241 108 262 98 287 101 327 81 360 74V132H0Z" fill="#473c83"/>
  <path d="M0 76Q44 86 75 105T199 121L250 118Q322 106 360 88V132H0Z" fill="#262458"/>
  <path d="M0 100Q45 97 126 128L228 132H0M291 132L360 104V132Z" fill="#141735"/>
  <g fill="#262458"><path v-for="i in 32" :key="i" :transform="'translate('+(i%2?i*3:360-i*3)+' '+(i%2?79+i:91+i*.85)+') scale('+(.4+(i*11%8)*.085)+')'" d="M0-25L-4-13H-2L-6-6H-3L-8 2H8L3-6H6L2-13H4Z"/></g>
</svg>
</template>
