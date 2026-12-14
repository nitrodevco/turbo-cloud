import json,sys,os
D=os.path.dirname(os.path.abspath(__file__))
o=json.load(open(os.path.join(D,f'out-{sys.argv[1]}.json'),encoding='utf-8'))
k={v:k for k,v in o['keys'].items()}
line=[]
said=set()
def flush():
    global line
    if line: print('    '+'  '.join(line)); line=[]
for r in o['rows']:
    if r[1]=='note': flush(); print('---',r[2])
    elif r[1]=='values': line.append(f"{k.get(r[3],r[3])}={','.join(f'{a[1:]}:{b}' for a,b in r[4].items()) or '-'}")
    elif r[1]=='say': said.add(r[2])
    elif r[1]=='chat' and r[4] not in said: line.append('W['+r[4]+']')
    elif r[1] in ('error','timeout') or r[1].startswith('refused'): flush(); print('  !!',r[1],k.get(r[3],r[3]) if len(r)>3 else '', r[-1] if r[1]=='error' else '')
flush()
