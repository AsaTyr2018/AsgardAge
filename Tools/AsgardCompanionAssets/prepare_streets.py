"""Vectorize actual native road_100 layers into cartographically registered roads.

No Imagegen output is consumed. Navigation is based on the original alpha masks;
this is a cartographic street network, not a 3D collision/navmesh guarantee.
Usage: prepare_streets.py maps.json extracted-texture-directory streets.json
"""
import json,sys
from pathlib import Path
import cv2,numpy as np
from PIL import Image

def polylines(mask):
 skeleton=cv2.ximgproc.thinning(mask.astype(np.uint8)*255)>0
 points=set(zip(*np.nonzero(skeleton)))
 def neighbors(p):
  y,x=p
  for dy,dx in ((-1,0),(1,0),(0,-1),(0,1),(-1,-1),(-1,1),(1,-1),(1,1)):
   q=(y+dy,x+dx)
   if q in points and not (dy and dx and ((y+dy,x) in points or (y,x+dx) in points)):yield q
 adjacency={p:list(neighbors(p)) for p in points};visited=set();result=[]
 def follow(start,next):
  path=[start];a,b=start,next
  while True:
   visited.add(tuple(sorted((a,b))));path.append(b)
   options=adjacency[b]
   if len(options)!=2:break
   c=options[0] if options[1]==a else options[1]
   if tuple(sorted((b,c))) in visited:break
   a,b=b,c
  return path
 for start in sorted(points,key=lambda p:(len(adjacency[p])==2,p)):
  for next in adjacency[start]:
   if tuple(sorted((start,next))) in visited:continue
   path=follow(start,next)
   if len(path)<2:continue
   # Retain exact junction endpoints; simplify only subpixel bends.
   xy=np.array([(x,y) for y,x in path],dtype=np.float32)
   simplified=cv2.approxPolyDP(xy,.65,False).reshape(-1,2)
   if len(simplified)>=2:result.append(simplified)
 return result

if __name__=='__main__':
 manifest=json.loads(Path(sys.argv[1]).read_text(encoding='utf-8'));root=Path(sys.argv[2]);roads=[];layers=0
 for m in manifest['Maps']:
  path=root/('roads-'+m['Key']+'.dds')
  if not path.exists():continue
  with Image.open(path) as im:rgba=np.asarray(im.convert('RGBA'));height,width=rgba.shape[:2]
  mask=rgba[:,:,3]>160
  # Discard tiny decoration/antialias islands, never bridge missing sections.
  n,labels,stats,_=cv2.connectedComponentsWithStats(mask.astype(np.uint8),8)
  sizes=np.where(stats[:,cv2.CC_STAT_AREA]>=20)[0];sizes=sizes[sizes!=0];mask=np.isin(labels,sizes)
  for points in polylines(mask):
   positions=[dict(X=round(m['X']+float(x)/width*m['Width'],2),Y=round(m['Y']+(1-float(y)/height)*m['Height'],2)) for x,y in points]
   roads.append(dict(Id=len(roads)+1,World=m['World'],Points=positions))
  layers+=1
 Path(sys.argv[3]).write_text(json.dumps(roads,separators=(',',':')),encoding='utf-8')
 print('Native road layers:',layers,'polylines:',len(roads),'vertices:',sum(len(r['Points']) for r in roads))
