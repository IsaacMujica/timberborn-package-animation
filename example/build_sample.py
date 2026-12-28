"""Makes the sample mod: one plain door for homes, and a moving part in a building that already exists. Usage: python build_sample.py <mod folder>"""
import json
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'tools'))
from doorkit import Part, write  # noqa: E402

NONE = {'X': 0.0, 'Y': 0.0, 'Z': 0.0}
WOOD = {'Folktails': 'BaseWood_LightBrown.Folktails', 'IronTeeth': 'BaseWood_Indigo.IronTeeth'}


def main(mod):
    folder = os.path.join(mod, 'PackageAnimationSample')
    os.makedirs(folder, exist_ok=True)
    for faction, wood in WOOD.items():
        leaf = Part('Leaf', (-.22, 0, -.02))            # it turns around its left edge
        for k in range(4):
            x = -.236 + .118 * k
            leaf.board([(x + .001, .015), (x + .117, .015), (x + .117, .55), (x + .001, .55)], -.007, .022, wood, k)
        leaf.board([(-.22, .26), (.22, .26), (.22, .31), (-.22, .31)], -.028, .012, wood, 6, 'x')
        name = f'PackageAnimationSample.PlainDoor.{faction}'
        write(os.path.join(folder, name + '.timbermesh'), [leaf])
        door = {
            'Id': name, 'Doorway': f'WindowsAtlas.{faction}', 'WithSpec': 'DwellingSpec', 'Model': f'PackageAnimationSample/{name}', 'Width': .5, 'Height': .66,
            'Parts': [{'Node': 'Leaf', 'Turn': {**NONE, 'Y': 100.0}}], 'When': 'Passing',
            'OpenSound': 'Environment.PackageAnimation.WoodOpen', 'CloseSound': 'Environment.PackageAnimation.WoodClose',
        }
        save(os.path.join(folder, name + '.blueprint.json'), {'PackageAnimationDoorSpec': door})
        # The same path as the game's own file, with only what is new.
        roll = {'Folktails': '#DynamiteRollAnimated.004', 'IronTeeth': '#DynamiteRollAnimated.005'}[faction]
        parts = {'Parts': [{'Node': roll, 'When': 'Working', 'Slide': {**NONE, 'X': .2}}], 'Opens': 2.0, 'Closes': 2.0}
        save(os.path.join(mod, 'Buildings', 'Landscaping', 'ExplosivesFactory', f'ExplosivesFactory.{faction}.blueprint.json'), {'PackageAnimationPartsSpec': parts})


def save(path, what):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, 'w') as out: json.dump(what, out, indent=2)


if __name__ == '__main__': main(sys.argv[1])
