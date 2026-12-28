// Every setting on the guessing page (docs/dev) and what its simulator makes of it, for Pages.cs to compare with the mod.
const {resolve,toFacts}=require('../docs/dev/rules.js');
const settings={who:['player','ai'],where:['air','ground'],load:['a2a','mixed','both','ground','arm','cargo','dstrike','dcap','awacs','laser','nothing'],
 target:['None','Air','Ship','Radar','Surface'],range:['in','out'],left:['all','main','gun','none'],home:['no','home','landing'],
 last:['none','near','far'],objective:['none','near','far'],pilot:['no','far','near']};
const keys=['human','onGround','target','targetDistance','weaponRange','cargo','drones','radarFitted','radarOn','lasing','armed','anyAmmo','ordnanceSpent',
 'air','surface','radar','surfaceSpent','airSpent','landing','headingHome','lastTarget','lastTargetDistance','hasObjective','objectiveDistance','rescue','rescueDistance'];
let all=[{}];
for(const s in settings)all=all.flatMap(a=>settings[s].map(v=>({...a,[s]:v})));
const lines=new Set(all.map(c=>{const f=toFacts(c),r=resolve(f);return[...keys.map(k=>f[k]),r.task,r.phase].join(' ')}));
process.stdout.write([...lines].join('\n')+'\n');
