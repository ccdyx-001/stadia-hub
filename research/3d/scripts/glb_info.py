import json, struct, sys
p = sys.argv[1]
b = open(p,'rb').read()
magic, ver, length = struct.unpack('<4sII', b[:12])
off=12; j=None
while off < length:
    clen, ctype = struct.unpack('<I4s', b[off:off+8]); data=b[off+8:off+8+clen]; off += 8+clen
    if ctype==b'JSON': j=json.loads(data.decode('utf-8'))
print('nodes:')
for i,n in enumerate(j.get('nodes',[])):
    print(i, n.get('name'), 'mesh=',n.get('mesh'), 'children=',n.get('children'), 'T=',[round(x,3) for x in n.get('translation',[])] if 'translation' in n else None, 'R=', n.get('rotation'))
print('meshes:', [(m.get('name'), len(m.get('primitives',[]))) for m in j.get('meshes',[])])
print('materials:', [(m.get('name'), m.get('pbrMetallicRoughness',{}).get('baseColorFactor')) for m in j.get('materials',[])])
