"""Export chosen collections from the roundness study for EliteCylinderAuthoring.Bake."""
import argparse
import json
import math
import sys
from pathlib import Path
import bpy
import bmesh
from mathutils.bvhtree import BVHTree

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


def ghost_lug(mesh, shells):
    mesh = mesh.copy()
    top, right, bottom, left, crown = [v.co for v in mesh.vertices]
    center = (top + bottom) * .5
    # The original tips cover 86% of the gap. Seat both tips just under the lips.
    half_span = (top.z - bottom.z) * .5 / .86 + .002
    top.z = center.z + half_span
    bottom.z = center.z - half_span
    for corner in (right, left):
        corner += .65 * (corner - center)
    outward = (crown - center).normalized()
    for point in (top, right, bottom, left):
        point[:] = seat_lug(point, outward, shells, -.006)
    mesh.update()
    return mesh


def inset_head(mesh, clasp=None):
    mesh = mesh.copy()
    bm = bmesh.new()
    bm.from_mesh(mesh)
    cap = max(bm.faces, key=lambda f: len(f.verts))
    bmesh.ops.inset_individual(bm, faces=[cap], thickness=.215, depth=0)
    for face in bm.faces:
        face.material_index = int(face != cap)
    if clasp is not None:
        # Trim the inset against two lines parallel to the clasp sides. Cutting
        # only the inset preserves the original arc where it meets the hoop.
        side = 1 if cap.calc_center_median().x > 0 else -1
        shoulder = max(abs(v.co.x) for v in clasp.vertices)
        tip = max((v.co for v in clasp.vertices), key=lambda p: p.y)
        slope = (shoulder - abs(tip.x)) / tip.y
        offset = shoulder + .19 * math.hypot(1, slope)
        for direction in (-1, 1):
            caps = [f for f in bm.faces if f.material_index == 0]
            edges = {e for face in caps for e in face.edges}
            verts = {v for edge in edges for v in edge.verts}
            bmesh.ops.bisect_plane(bm, geom=[*caps, *edges, *verts],
                                   plane_co=(side*offset, 0, cap.verts[0].co.z),
                                   plane_no=(side, direction*slope, 0), dist=1e-6)
        for face in bm.faces:
            if face.material_index == 0:
                center = face.calc_center_median()
                face.material_index = int(side*center.x + slope*abs(center.y) < offset)
    bm.to_mesh(mesh)
    bm.free()
    return mesh


def neutral_shell(mesh, lug_center_z):
    # The upper edge disappears under the batter hoop. Split the shell itself
    # so the diamonds stay in front without adding coplanar overlay geometry.
    mesh = mesh.copy()
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bmesh.ops.bisect_plane(bm, geom=[*bm.faces, *bm.edges, *bm.verts],
                           plane_co=(0, 0, lug_center_z), plane_no=(0, 0, 1), dist=1e-6)
    for face in bm.faces:
        face.material_index = int(face.calc_center_median().z > lug_center_z)
    bm.to_mesh(mesh)
    bm.free()
    return mesh


def shell_surfaces(group):
    return [BVHTree.FromPolygons([v.co for v in obj.data.vertices],
                                 [list(f.vertices) for f in obj.data.polygons])
            for obj in group.objects if obj.name.split('.')[0] == 'Shell']


def seat_lug(point, outward, shells, clearance):
    # Intersect the actual faceted shell, including the curved waist on flat flams.
    start = point + outward
    hits = [tree.ray_cast(start, -outward) for tree in shells]
    surface = min((hit for hit in hits if hit[0] is not None), key=lambda hit: hit[3])[0]
    return surface + clearance*outward


def neutral_lug(mesh, shell_height, shells):
    mesh = mesh.copy()
    top, right, bottom, left, crown = [v.co for v in mesh.vertices]
    center = (top + bottom) * .5
    outward = (crown - center).normalized()
    lower_lip = .34 + .122 + .026
    upper_lip = .34 + shell_height - .075 - .026
    # Extend the tapered ends underneath both lips so the visible hardware
    # still has width at the junction after projection and antialiasing.
    hoop_overlap = .096
    bottom.z = lower_lip - hoop_overlap
    top.z = upper_lip + hoop_overlap
    for corner in (left, right):
        corner += .24 * (corner - center)
    for point in (top, right, bottom, left):
        # Bury the perimeter so only the raised facets form the silhouette.
        point[:] = seat_lug(point, outward, shells, -.006)
    mesh.update()
    return mesh


def accent_mesh(name, mesh, shells):
    if name.startswith('Batter hoop'):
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
        # Keep the faceted white crown proud. Its four edges sit just above
        # the shell and the dark perimeter ends just inside the shell surface.
        for i, point in enumerate(verts):
            if i != 4:
                verts[i] = seat_lug(point, outward, shells, .009 if i < 4 else -.002)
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


def strip_lug(mesh, dynamic, shell_height):
    top, right, bottom, left, crown = [v.co.copy() for v in mesh.vertices]
    middle = (top + bottom) * .5
    tangent = (right - left).normalized()
    outward = (crown - middle).normalized()
    # Match the visible height of the compressed hoop wall in gameplay units.
    wall = .098 if dynamic == 'Ghost' else .124
    half_width = .5 * (.5 * wall * .145) / math.hypot(tangent.x * WIDTH, tangent.y * DEPTH)
    lower = .34 + .122
    upper = .34 + shell_height - .075
    # Continue slightly under the lips so there is no shell-colored gap.
    xs = [-half_width, half_width]
    if dynamic == 'Accent':
        xs = [-1.85*half_width, *xs, 1.85*half_width]
    verts = []
    for z in (lower-.003, upper+.003):
        for x in xs:
            point = middle + x*tangent + .028*outward
            point.z = z
            verts.append(point)
    count = len(xs)
    faces = [(i, i+1, i+1+count, i+count) for i in range(count-1)]
    strip = bpy.data.meshes.new('Vertical tension strip')
    strip.from_pydata(verts, [], faces)
    for f in strip.polygons:
        if f.normal.dot(outward) < 0:
            f.flip()
        f.material_index = int(dynamic == 'Accent' and f.index != 1)
    return strip


parser = argparse.ArgumentParser()
parser.add_argument('output', type=Path)
parser.add_argument('--half-height', choices=['diamonds', 'strips', 'bare'], help='Export a half-height hardware study instead of the gameplay proportions.')
args = parser.parse_args(sys.argv[sys.argv.index('--') + 1:])
height_scale = .5 if args.half_height else 2 / 3
out = args.output
out.mkdir(parents=True, exist_ok=True)
for form, segments in [('Single',20),('Nonflat',20),('Flat',24)]:
    for dynamic in ('Ghost','Neutral','Accent'):
        group = bpy.data.collections[f'{form}-{segments}-{dynamic}']
        height = .57 * (.8 * {'Ghost':.5, 'Neutral':1, 'Accent':1.5}[dynamic])**(1/3)
        shells = shell_surfaces(group)
        clasp = next((o.data for o in group.objects if o.name.startswith('Joining diamond')), None)
        if dynamic == "Neutral":
            lug = next(o for o in group.objects if o.name.startswith("Faceted"))
            lug_center_z = lug.data.vertices[4].co.z  # Crown shared by the four diamond facets.
        slots = {}
        vertices, normals, uv = [], [], []
        indices = {}
        for obj in group.objects:
            if obj.type != 'MESH':
                continue
            mesh = obj.data
            name = obj.name.split('.')[0]
            if args.half_height == 'bare' and (name.startswith('Faceted') or name == 'Straight shell seam'):
                continue
            if dynamic != 'Ghost' and name in ('Batter hoop', 'Resonant hoop'):
                mesh = thicken_hoop(mesh, name == 'Batter hoop')
            if args.half_height == 'strips' and name.startswith('Faceted'):
                mesh = strip_lug(mesh, dynamic, height)
            elif dynamic == 'Ghost' and name.startswith('Faceted'):
                mesh = ghost_lug(mesh, shells)
            elif dynamic == 'Neutral' and name.startswith('Faceted'):
                mesh = neutral_lug(mesh, height, shells)
            elif name.startswith('Inset'):
                mesh = inset_head(mesh, clasp)
            elif name == 'Shell' and dynamic == 'Neutral':
                mesh = neutral_shell(mesh, lug_center_z)
            elif dynamic == 'Accent':
                mesh = accent_mesh(name, mesh, shells)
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
                # The lowest shell loop forms only the bevel below the resonant
                # hoop. The next loop seats the straight wall inside the hoop.
                if role == 'Shell' and any(coords[i].z <= lo[2] + 1e-6 for i in tri.vertices):
                    continue
                outline = tri.material_index == 1 and (dynamic == 'Accent' or (name == 'Shell' and dynamic == 'Neutral'))
                surface = 'GemRing' if name.startswith('Inset') and tri.material_index == 1 else role
                triangles = slots.setdefault('Ghost' if outline else surface, [])
                # Swapping Blender Y and Z reverses handedness. Restore outward winding.
                for li in reversed(tri.loops):
                    loop = mesh.loops[li]
                    p = coords[loop.vertex_index]
                    n = mesh.corner_normals[li].vector
                    pos, normal = gameplay_vertex(p, n, role == "Base", height)
                    if role != 'Base':
                        # Compress toward the tilted shell seat at each depth, leaving the base intact.
                        seat = .069 + HEAD_SLOPE * (pos[2]-CENTER)
                        pos[1] = seat + height_scale*(pos[1]-seat)
                        nx, ny, nz = normal
                        corrected = (nx, ny / height_scale, nz - HEAD_SLOPE * (1 / height_scale - 1) * ny)
                        length = math.sqrt(sum(v*v for v in corrected))
                        normal = [v/length for v in corrected]
                    tex = list(layer.data[li].uv) if layer else [0,0]
                    if role == 'Shell' or name.startswith('Inset'):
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
