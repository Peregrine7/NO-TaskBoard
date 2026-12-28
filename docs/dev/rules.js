// FlightRules.Resolve, rule for rule and in the same order. The first that applies decides.
// The tests compare this with the mod, for every setting on the page.
const isFighter=f=>f.air>0&&f.air>=10*Math.max(f.surface,f.radar);
const isSupport=t=>t==='Awacs'||t==='MissileDefence';
const against=k=>({Air:'Intercept',Ship:'AntiShip',Radar:'Sead',Surface:'Strike'}[k]||'None');
function likely(f){
  if(f.lasing)return'MissileDefence';if(f.drones!=='None')return f.drones;if(f.cargo)return'Transport';if(f.radarFitted)return'Awacs';
  if(f.air<=0&&f.surface<=0&&f.radar<=0)return'None';if(isFighter(f))return'Cap';return f.radar>f.surface?'Sead':'Strike';
}
const spent=(t,f)=>['Strike','Sead','AntiShip'].includes(t)?f.surfaceSpent:['Intercept','Cap','Escort'].includes(t)?f.airSpent:false;
function committed(f){
  if(f.target==='None')return false;if(!f.human)return true;if(f.weaponRange<=0)return false;if(f.asked)return true;const t=likely(f);
  if(t==='Cap')return f.target==='Air'&&!f.airSpent;if(t==='Strike'||t==='Sead')return f.target!=='Air'&&!f.surfaceSpent;return f.targetDistance<=f.weaponRange;
}
const winchester=f=>f.armed&&!f.cargo&&!isSupport(likely(f))&&(!f.anyAmmo||f.ordnanceSpent&&f.target==='None');
const attacking=f=>f.lastTarget!=='None'&&!f.surfaceSpent;
const RULES=[
 ['A player going for a downed pilot',f=>f.rescue,f=>['Csar',f.rescueDistance<=500?'Active':f.onGround?'Ground':'EnRoute']],
 ['On the ground: judged by the loadout',f=>f.onGround,f=>[likely(f),'Ground']],
 ['Its laser is on a missile',f=>f.lasing,()=>['MissileDefence','Active']],
 ['Landing, or out of weapons',f=>f.landing||winchester(f),()=>['Rtb','Rtb']],
 ['Drones aboard',f=>f.drones!=='None',f=>[f.drones,(f.human?f.target!=='None'&&f.targetDistance<=20000:f.hasObjective&&f.objectiveDistance<=20000)?'Active':'EnRoute']],
 ['Cargo aboard, and no target if a player flies it',f=>f.cargo&&(!f.human||f.target==='None'),()=>['Transport','EnRoute']],
 ['Brought a surveillance radar',f=>likely(f)==='Awacs',f=>f.headingHome&&!f.radarOn?['Rtb','Rtb']:['Awacs','EnRoute']],
 ['A player whose main weapons are gone',f=>f.human&&!committed(f)&&spent(likely(f),f),()=>['Rtb','Rtb']],
 ['A selected target that suits the loadout',f=>committed(f),f=>[against(f.target),f.targetDistance<=f.weaponRange?'Active':'EnRoute']],
 ['An AI with a mission objective',f=>f.hasObjective&&!f.human,f=>[likely(f),f.objectiveDistance<=10000?'Active':'EnRoute']],
 ['Within 10 km of what it last attacked',f=>attacking(f)&&f.lastTargetDistance<=10000,f=>[against(f.lastTarget),'Active']],
 ['Pointed at home for a while, no target',f=>f.headingHome,()=>['Rtb','Rtb']],
 ['Nothing else: its last attack, or else its loadout',()=>true,f=>[attacking(f)?against(f.lastTarget):likely(f),'EnRoute']]];
function resolve(f){const i=RULES.findIndex(r=>r[1](f));const[task,phase]=RULES[i][2](f);return{rule:i,task,phase}}
// From the controls on the page to what the mod reads from the game.
function toFacts(c){
  const L={a2a:[1000,0,0],mixed:[1200,100,0],both:[400,1000,0],ground:[0,1000,0],arm:[0,200,800]}[c.load]||[0,0,0],arms=L.some(Boolean),main=c.load==='a2a'||c.load==='mixed'?'air':'surface';
  const none=c.left==='none',gun=c.left==='gun',gone=c.left==='main'||gun||none;
  return{human:c.who==='player',onGround:c.where==='ground',target:c.target,asked:false,targetDistance:c.range==='in'?10000:40000,
   weaponRange:c.target!=='None'&&arms&&!none?20000:0,cargo:c.load==='cargo',drones:c.load==='dstrike'?'DroneStrike':c.load==='dcap'?'DroneCap':'None',
   radarFitted:c.load==='awacs',radarOn:c.load==='awacs'&&c.home!=='home',lasing:c.load==='laser',armed:arms,anyAmmo:arms&&!none,ordnanceSpent:arms&&(gun||none),
   air:L[0],surface:L[1],radar:L[2],surfaceSpent:(L[1]>0||L[2]>0)&&(gun||none||gone&&main==='surface'),airSpent:L[0]>0&&(gun||none||gone&&main==='air'),
   landing:c.home==='landing',headingHome:c.home==='home',lastTarget:c.last==='none'?'None':'Surface',lastTargetDistance:c.last==='near'?5000:30000,
   hasObjective:c.objective!=='none',objectiveDistance:c.objective==='near'?5000:40000,rescue:c.pilot!=='no'&&c.who==='player',rescueDistance:c.pilot==='near'?300:8000};
}
if(typeof module!=='undefined')module.exports={resolve,toFacts};
