import sys
v=sorted(float(l.split("\t")[3]) for l in open(sys.argv[1],encoding="utf8") if l.count("\t")>=3)
k=len(v);print(k,"mean",round(sum(v)/k,1),"p50",v[k//2],"p95",v[int(k*.95)],"max",v[-1],">80:",sum(x>80 for x in v),">300:",sum(x>300 for x in v))
