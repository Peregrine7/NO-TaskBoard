// The mod's own task icons, ported from TaskIcons.cs: points from -1 to 1, y up.
const arc=(x,y,w,h,a,b)=>[.15,...Array.from({length:17},(_,i)=>{const t=(a+(b-a)*i/16)*Math.PI/180;return[x+w*Math.cos(t),y+h*Math.sin(t)]}).flat()];
const track=()=>[.15,...[...Array(17)].flatMap((_,i)=>{const t=(-90+180*i/16)*Math.PI/180;return[.42+.45*Math.cos(t),.45*Math.sin(t)]}),...[...Array(17)].flatMap((_,i)=>{const t=(90+180*i/16)*Math.PI/180;return[-.42+.45*Math.cos(t),.45*Math.sin(t)]}),.42,-.45];
const STROKES={
Strike:[[.15,0,.85,0,-.4],[.15,-.45,.05,0,-.42,.45,.05],[.15,-.75,-.8,.75,-.8]],
AntiShip:[[.15,0,.85,0,-.25],[.15,-.45,.2,0,-.27,.45,.2],[.15,-.85,-.8,-.57,-.6,-.28,-.8,0,-.6,.28,-.8,.57,-.6,.85,-.8]],
Sead:[[.3,-.6,-.6],arc(-.6,-.6,.65,.65,0,90),arc(-.6,-.6,1.2,1.2,0,90),[.15,-.75,.8,.8,-.75]],
DroneStrike:[...[-.6,0,.6].flatMap(x=>[[.12,x,.75,x,-.3],[.12,x-.22,-.05,x,-.32,x+.22,-.05]]),[.15,-.85,-.8,.85,-.8]],
Intercept:[[.15,-.85,.6,-.35,0,-.85,-.6],[.15,.85,.6,.35,0,.85,-.6],[.28,0,0]],
Cap:[track()],DroneCap:[track(),[.24,-.4,0],[.24,0,0],[.24,.4,0]],
Awacs:[[.32,0,0],arc(0,0,.45,.45,-50,50),arc(0,0,.45,.45,130,230),arc(0,0,.85,.85,-50,50),arc(0,0,.85,.85,130,230)],
MissileDefence:[[.15,0,.85,.65,.6,.65,0,.42,-.48,0,-.85,-.42,-.48,-.65,0,-.65,.6,0,.85]],
Recon:[arc(0,-.65,1.07,1.07,37,143),arc(0,.65,1.07,1.07,217,323),[.42,0,0]],
Transport:[arc(0,.15,.75,.65,0,180),[.12,-.75,.15,.75,.15],[.12,-.75,.15,-.2,-.45],[.12,.75,.15,.2,-.45],[.4,-.08,-.65,.08,-.65]],
Csar:[arc(0,0,.82,.82,0,360),[.22,0,.4,0,-.4],[.22,-.4,0,.4,0]],
Rtb:[[.15,-.8,0,0,.75,.8,0],[.15,-.52,.2,-.52,-.75,.52,-.75,.52,.2]],
None:[[.15,0,.7,.7,0,0,-.7,-.7,0,0,.7]]};
const COLOUR={Strike:'strike',Sead:'strike',AntiShip:'strike',DroneStrike:'strike',Intercept:'air',Cap:'air',DroneCap:'air',Awacs:'support',MissileDefence:'support',Transport:'transport',Csar:'transport',Recon:'recon',Escort:'escort',Rtb:'rtb',None:'other'};
const NAME={Strike:'STRIKE',Sead:'SEAD',AntiShip:'ANTI-SHIP',DroneStrike:'DRONE STRIKE',Intercept:'INTERCEPT',Cap:'CAP',DroneCap:'DRONE CAP',Awacs:'AWACS',MissileDefence:'MSL DEF',Transport:'TRANSPORT',Csar:'CSAR',Recon:'RECON',Escort:'ESCORT',Rtb:'RTB',None:'NO TASK'};
const col=t=>`var(--${COLOUR[t]||'other'})`;
const icon=(t,x,y,r,c=col(t))=>(STROKES[t]||[]).map(([w,...p])=>{let d='';for(let i=0;i<p.length;i+=2)d+=(i?'L':'M')+(x+p[i]*r).toFixed(1)+' '+(y-p[i+1]*r).toFixed(1);if(p.length===2)d+='h.01';return`<path d="${d}" fill="none" stroke="${c}" stroke-width="${(w*r).toFixed(1)}" stroke-linecap="round" stroke-linejoin="round"/>`}).join('');
const badge=(t,s=28)=>`<svg width="${s}" height="${s}" viewBox="0 0 32 32" aria-hidden="true">${icon(t,16,16,13)}</svg>`;
// An aircraft seen from above, nose along `deg` (0 is up).
const jet=(x,y,deg,s=1,c='var(--ink)')=>`<path transform="translate(${x} ${y}) rotate(${deg}) scale(${s})" fill="${c}" d="M0-16 3-5 15 5 15 8 3 5 2 12 7 16 0 14-7 16-2 12-3 5-15 8-15 5-3-5Z"/>`;
