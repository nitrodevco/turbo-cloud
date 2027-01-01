import json,sys,os
D=os.path.dirname(os.path.abspath(__file__))
o=json.load(open(os.path.join(D,f'out-{sys.argv[1]}.json'),encoding='utf-8'))
k={v:k for k,v in o['keys'].items()}
cls={i[0]:i[2] for i in o['items']}
line=[]
said=set()
def flush():
    global line
    if line: print('    '+'  '.join(line)); line=[]
for r in o['rows']:
    if r[1]=='note': flush(); print('---',r[2])
    elif r[1]=='values': line.append(f"{k.get(r[3],r[3])}={','.join(f'{a[1:]}:{b}' for a,b in r[4].items()) or '-'}")
    elif r[1]=='click': line.append('>'+k.get(r[2],r[2]))
    elif r[1]=='state' and r[2] in k and not cls.get(r[2],'').startswith('wf_'): line.append(f'{r[0]}ms {k[r[2]]}:s{r[9]}')
    elif r[1]=='set' and r[2] in k: line.append(f'{k[r[2]]}@{r[4]},{r[5]},z{r[6]},d{r[7]}')
    elif r[1]=='at': line.append(f'u{r[2]}@{r[3]},{r[4]}')
    elif r[1]=='effect': line.append(f'u{r[2]}:fx{r[3]}>{r[4]}')
    elif r[1]=='packet': line.append(f'{r[2]}[{r[3]}]')
    elif r[1]=='say': said.add(r[2])
    elif r[1]=='chat' and r[4] not in said: line.append('W['+r[4]+']')
    elif r[1] in ('error','timeout') or r[1].startswith('refused'): flush(); print('  !!',r[1],k.get(r[3],r[3]) if len(r)>3 else '', r[-1] if r[1]=='error' else '')
flush()
