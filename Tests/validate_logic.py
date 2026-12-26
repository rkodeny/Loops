"""Independent executable model of the C# map and Q-update (no Unity dependency).
Not a substitute for compiling or playing the C# game in Unity.
"""
from pathlib import Path
from collections import deque
import math, random, re, statistics

source = Path(__file__).resolve().parents[1]/"Assets/Loops/Runtime/LoopCore.cs"
rows = re.findall(r'^\s*"([#PRSEAB12.rpH]+)"[,)]',source.read_text(),re.M)
assert len(rows)==36 and all(len(r)==13 for r in rows)

class Mission:
    def __init__(self,rr):
        self.rows=rr; self.w=len(rr[0]); self.h=len(rr)
        self.tiles=''.join(rr); self.n=len(self.tiles)
        for c in 'PRSE': assert self.tiles.count(c)==1
        self.p,self.r,self.s,self.e=(self.tiles.index(c) for c in 'PRSE')
        self.required=(1 if 'A' in self.tiles else 0)|(2 if 'B' in self.tiles else 0)
    def move(self,p,a,mask,robot):
        x,y=p%self.w,p//self.w
        dx,dy=[(0,-1),(0,1),(-1,0),(1,0)][a]
        x+=dx;y+=dy
        if not (0<=x<self.w and 0<=y<self.h):return p
        n=y*self.w+x;c=self.tiles[n]
        if c=='#' or (c=='r' and not robot) or (c=='p' and robot):return p
        if c=='1' and not mask&1 or c=='2' and not mask&2:return p
        return n
    def dist(self,a,b):
        return abs(a%self.w-b%self.w)+abs(a//self.w-b//self.w)
    def player_path(self):
        q=deque([(self.p,0,0)]);seen={(self.p,0)}
        while q:
            p,m,steps=q.popleft()
            if p==self.e and m&self.required==self.required:return steps
            for a in range(4):
                n=self.move(p,a,m,False)
                if self.tiles[n]=='H':n=self.p
                nm=m|(1 if self.tiles[n]=='A' else 2 if self.tiles[n]=='B' else 0)
                if (n,nm) not in seen:seen.add((n,nm));q.append((n,nm,steps+1))
    def robot_path(self,mask):
        q=deque([(self.r,0)]);seen={self.r}
        while q:
            p,steps=q.popleft()
            if p==self.s:return steps
            for a in range(4):
                n=self.move(p,a,mask,True)
                if self.tiles[n]=='H':n=self.r
                if n not in seen:seen.add(n);q.append((n,steps+1))

class Agent:
    def __init__(self,m,seed,q=None):
        self.m=m;self.rng=random.Random(seed);self.q=list(q) if q is not None else [0.]*(m.n*16);self.decisions=0
    def key(self,p,m,a):return (p*4+(m&3))*4+a
    def act(self,p,mask,train=False,random_only=False,greedy=False):
        eps=max(.08,.85*math.exp(-self.decisions/850))
        rng=self.rng
        if random_only or (not greedy and rng.random()<eps):a=rng.randrange(4)
        else:
            start=rng.randrange(4)
            a=max(((start+k)%4 for k in range(4)),key=lambda a:self.q[self.key(p,mask,a)])
        n=self.m.move(p,a,mask,True);success=n==self.m.s
        if self.m.tiles[n]=='H':n=self.m.r;reward=-1;success=False
        else:
            reward=(10 if success else -.23 if n==p else -.05)+.96*(0 if success else -.045*self.m.dist(n,self.m.s))+.045*self.m.dist(p,self.m.s)
        if train and not random_only:
            future=0 if success else max(self.q[self.key(n,mask,i)] for i in range(4))
            ki=self.key(p,mask,a);self.q[ki]+=.24*(reward+.96*future-self.q[ki]);self.decisions+=1
        return n,success,reward
    def rollout(self,mask,cap=160,**kwargs):
        p=self.m.r;total=0
        for i in range(1,cap+1):
            p,ok,r=self.act(p,mask,**kwargs);total+=r
            if ok:return True,i,total
        return False,cap,total

for i in range(4):
    m=Mission(rows[i*9:i*9+9]); path=m.player_path(); bot=m.robot_path(m.required)
    assert path is not None and bot is not None,(i+1,path,bot)
    for mask in range(4):
        if m.required and (mask&m.required)!=m.required:
            assert m.robot_path(mask) is None,(i+1,mask,"Robot can bypass a required gate")
    random_wins=[];q_wins=[];qsteps=[]
    for seed in range(12):
        q=Agent(m,seed)
        for _ in range(120):q.rollout(m.required,train=True)
        frozen=Agent(m,seed+1000,q.q);rand=Agent(m,seed+1000)
        before=frozen.q[:]
        qq=[frozen.rollout(m.required,greedy=True) for _ in range(30)]
        rr=[rand.rollout(m.required,random_only=True) for _ in range(30)]
        assert frozen.q==before and frozen.decisions==0
        q_wins.extend(x[0] for x in qq);random_wins.extend(x[0] for x in rr);qsteps.extend(x[1] for x in qq)
    print(f"Mission {i+1}: player minimum {path}, robot minimum {bot}; frozen Q {sum(q_wins)}/{len(q_wins)}, random {sum(random_wins)}/{len(random_wins)}, Q mean decisions {statistics.mean(qsteps):.1f}")
    assert sum(q_wins)>sum(random_wins)
print("PASS: dimensions, reachability, required gate dependencies, frozen-policy isolation and seeded learning comparison.")
