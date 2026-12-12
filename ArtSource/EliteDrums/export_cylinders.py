"""Export chosen collections from the roundness study for EliteCylinderAuthoring.Bake."""
import json
import math
import sys
from pathlib import Path
import bpy
import bmesh

# Root-space dimensions measured on the Elite volume cymbal prefabs.
WIDTH = .19397 * .90
DEPTH = .09805 * .90
CENTER = .07885
HEAD_SLOPE = .37 / .93
# Slope between the front and rear vertices on the foot's lower rim.
FOOT_SLOPE = (.0445079 - .0127401) / (.167095 + .009395)


def gameplay_vertex(p, n, base, shell_height):
    depth = p.y * DEPTH
    if base:
        scale = WIDTH
        slope = HEAD_SLOPE - FOOT_SLOPE
        y = .01274 + p.z * scale + slope*depth
    else:
        # Stretch only the shell between the two parallel hoops.
        span = shell_height - .122 - .075
        t = max(0, min(1, (p.z - .34 - .122) / span))
        rise = t*t*(3-2*t)
        slope = HEAD_SLOPE
        extra_height = .084 * shell_height
        y = .069 + (p.z-.34)*.145 + extra_height*rise + slope*depth
        scale = .145 + 6*t*(1-t)/span*extra_height
    # Inverse-transpose of the position transform, including the shear.
    up = n.z / scale
    normal = (n.x / WIDTH, up, n.y / DEPTH - slope*up)
    length = math.sqrt(sum(v*v for v in normal))
    return [p.x*WIDTH, y, CENTER+depth], [v/length for v in normal]


def thicken_hoop(mesh, top):
    # Each hoop uses four contour loops. Grow its outer lip from the inner
    # crown edge and deepen the wall toward the shell, preserving its seat.
    mesh = mesh.copy()
    count = len(mesh.vertices) // 4
    rows = [0, 1, 2] if top else [3, 2, 1]
    for i in range(count):
        lower, upper, inner = [mesh.vertices[r*count+i].co for r in rows]
        dx = (upper.x - inner.x)*.48
        dy = (upper.y - inner.y)*.48
        for point in (lower, upper):
            point.x += dx
            point.y += dy
        lower.z += -.026 if top else .026
    mesh.update()
    return mesh


def ghost_lug(mesh):
    mesh = mesh.copy()
    top, right, bottom, left, crown = [v.co for v in mesh.vertices]
    center = (top + bottom) * .5
    # The original tips cover 86% of the gap. Seat both tips just under the lips.
    half_span = (top.z - bottom.z) * .5 / .86 + .002
    top.z = center.z + half_span
    bottom.z = center.z - half_span
    for corner in (right, left):
        corner += .65 * (corner - center)
    mesh.update()
    return mesh


def accent_mesh(name, mesh):
    if name.startswith('Inset'):
        mesh = mesh.copy()
        bm = bmesh.new()
        bm.from_mesh(mesh)
        cap = max(bm.faces, key=lambda f: len(f.verts))
        bmesh.ops.inset_individual(bm, faces=[cap], thickness=.215, depth=0)
        for face in bm.faces:
            face.material_index = int(face != cap)
        bm.to_mesh(mesh)
        bm.free()
    elif name.startswith('Batter hoop'):
        # Carry the dark ring onto the inside bevel, where the raised hoop
        # otherwise hides part of the flat ring at the front of the head.
        mesh = mesh.copy()
        crown = max(v.co.z for v in mesh.vertices)
        for face in mesh.polygons:
            heights = [mesh.vertices[i].co.z for i in face.vertices]
            if min(heights) < crown - .001 and min(heights) > crown - .05:
                face.material_index = 1
    elif name.startswith('Faceted'):
        verts = [v.co.copy() for v in mesh.vertices]
        # Clip a concentric, similar diamond at the two shell-facing hoop edges.
        middle = (verts[0] + verts[2]) * .5
        outward = (verts[4] - middle).normalized()
        verts = [v + .022*outward for v in verts]
        middle = (verts[0] + verts[2]) * .5
        outer = [middle + 1.85*(p-middle) for p in verts[:4]]
        faces = [tuple(p.vertices) for p in mesh.polygons]
        # Lug half-height is .43 of the original clear span. Each thickened
        # hoop extends .026 units into that span.
        limit = (verts[0].z-middle.z) * (.5/.43) - .026
        for tip, sign in ((0, 1), (2, -1)):
            clipped = []
            for side in (1, 3):
                t = sign*limit/(outer[tip].z-middle.z)
                cut = outer[side].lerp(outer[tip], t)
                start = len(verts)
                verts.extend([cut, outer[side]])
                faces.append((tip, side, start+1, start))
                clipped.append(start)
            faces.append((tip, *clipped))
        mesh = bpy.data.meshes.new('Flanked lug')
        mesh.from_pydata(verts, [], faces)
        for face in list(mesh.polygons)[4:]:
            if face.normal.dot(outward) < 0:
                face.flip()
            face.material_index = 1
    elif name.startswith('Joining diamond'):
        # Extend the seat at either side of the crown, flush to its bottom,
        # preserving the straight vertical seam on the shell.
        mesh = mesh.copy()
        bm = bmesh.new()
        bm.from_mesh(mesh)
        original = list(bm.verts)
        for col, sign in [(0,-1),(6,1)]:
            edge = [original[row+col] for row in (0,7,14)]
            outer = [bm.verts.new((v.co.x+sign*.087,v.co.y,v.co.z+.001)) for v in edge]
            for i in range(2):
                face = bm.faces.new([edge[i],outer[i],outer[i+1],edge[i+1]])
                face.normal_update()
                if face.normal.z < 0:
                    face.normal_flip()
                face.material_index = 1
        bm.to_mesh(mesh)
        bm.free()
    return mesh


out = Path(sys.argv[sys.argv.index('--') + 1])
out.mkdir(parents=True, exist_ok=True)
for form, segments in [('Single',20),('Nonflat',20),('Flat',24)]:
    for dynamic in ('Ghost','Neutral','Accent'):
        group = bpy.data.collections[f'{form}-{segments}-{dynamic}']
        height = .57 * (.8 * {'Ghost':.5, 'Neutral':1, 'Accent':1.5}[dynamic])**(1/3)
        slots = {}
        vertices, normals, uv = [], [], []
        indices = {}
        for obj in group.objects:
            if obj.type != 'MESH':
                continue
            mesh = obj.data
            name = obj.name.split('.')[0]
            if dynamic != 'Ghost' and name in ('Batter hoop', 'Resonant hoop'):
                mesh = thicken_hoop(mesh, name == 'Batter hoop')
            if dynamic == 'Ghost' and name.startswith('Faceted'):
                mesh = ghost_lug(mesh)
            if dynamic == 'Accent' or (dynamic == 'Neutral' and name.startswith('Inset')):
                mesh = accent_mesh(name, mesh)
            mesh.calc_loop_triangles()
            role = ('Base' if name=='Cymbal foot' else 'Shell' if name=='Shell' else
                    'Hoop' if 'hoop' in name.lower() and 'Joining' not in name else
                    'Head' if name.startswith('Inset') else 'Lug' if name.startswith('Faceted') else 'Metal')
            if role in ('Lug','Head') and dynamic!='Neutral':
                role = dynamic
            if role=='Lug':
                role='Metal'
            layer = mesh.uv_layers.active
            coords = [v.co for v in mesh.vertices]
            lo = [min(v[i] for v in coords) for i in range(3)]
            hi = [max(v[i] for v in coords) for i in range(3)]
            for tri in mesh.loop_triangles:
                outline = dynamic == 'Accent' and tri.material_index == 1
                surface = 'GemRing' if role == 'Head' and tri.material_index == 1 else role
                triangles = slots.setdefault('Ghost' if outline else surface, [])
                # Swapping Blender Y and Z reverses handedness. Restore outward winding.
                for li in reversed(tri.loops):
                    loop = mesh.loops[li]
                    p = coords[loop.vertex_index]
                    n = mesh.corner_normals[li].vector
                    pos, normal = gameplay_vertex(p, n, role == "Base", height)
                    tex = list(layer.data[li].uv) if layer else [0,0]
                    if role in ('Shell','Head'):
                        tex = [(p[i]-lo[i])/max(hi[i]-lo[i],1e-6) for i in (0,1)]
                        if role=='Head' and form=='Flat':
                            tex[0]=abs(2*tex[0]-1)*.5+.5
                        if role=='Head' and form=='Nonflat' and lo[0]>=-.0001:
                            tex[0]=1-tex[0]
                    key=tuple(round(x,7) for x in [*pos,*normal,*tex])
                    if key not in indices:
                        indices[key]=len(indices)
                        vertices.extend(key[:3]); normals.extend(key[3:6]); uv.extend(key[6:8])
                    triangles.append(indices[key])
        data=dict(vertices=vertices,normals=normals,uv=uv,
                  slots=[dict(role=k,indices=v) for k,v in slots.items()])
        (out/f'{form}{dynamic}.json').write_text(json.dumps(data,separators=(',',':')))
