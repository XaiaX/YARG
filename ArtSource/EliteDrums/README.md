# Elite cylindrical drums

The Blender file contains the nine authored geometry variants. Singles use 20 segments around the circle. Non-flat flams use 20 per exposed lobe. Flat flams use 24 around the ends and an 18% waist. The three shell volumes are in the ratio 1:2:3. Compact flat flams reuse the wide mesh. The gameplay export scales the drum to two-thirds of its original height above the tilted seat, including the hoops and diamond hardware. The base retains its authored dimensions.

To rebuild from the Unity project root, export the collections to a temporary directory, then run the installed Unity editor with that directory in its environment.

```sh
export YARG_ELITE_CYLINDER_SOURCE="$(mktemp -d)"
blender -b 'ArtSource/EliteDrums/Cylindrical drums.blend' --python-exit-code 1 \
  --python ArtSource/EliteDrums/export_cylinders.py -- "$YARG_ELITE_CYLINDER_SOURCE"
"$UNITY_EDITOR" -batchmode -nographics -quit -projectPath "$PWD" \
  -executeMethod YARG.Editor.EliteCylinderAuthoring.Bake -logFile /tmp/elite-cylinders.log
```

The exporter preserves loop normals and hoop UVs when converting Blender geometry to Unity coordinates. The bake creates one mesh per variant, assigns its material slots and writes the game-ready prefabs in `Assets/Resources/EliteCylinders`.
