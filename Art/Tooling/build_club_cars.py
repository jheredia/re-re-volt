"""Export the club's four car families.

Run Blender in background mode with --python build_club_cars.py --
followed by a Blender source directory and a Unity mesh JSON directory.
"""
import math
import sys
from pathlib import Path

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))

from build_club_buggy import PALETTE, create_buggy, export_model, mesh_part, shell, tube

PALETTE.update({
    **dict.fromkeys(("Body_TouringCabin", "Body_TouringSpoiler"), (.29, .52, .27)),
    **dict.fromkeys(("Body_TruckCab", "Body_TruckBedLeft", "Body_TruckBedRight", "Body_TruckTailgate"),
                    (.78, .49, .135)),
    **dict.fromkeys(("Body_DriftCabin", "Body_DriftHood", "Body_DriftWing"), (.27, .42, .68)),
    **dict.fromkeys(("Detail_TouringGlass", "Detail_TruckGlass", "Detail_DriftGlass"), (.046, .088, .106)),
    **dict.fromkeys(("Detail_TouringTrim", "Detail_TruckTrim", "Detail_DriftTrim"), (.066, .078, .086)),
    **dict.fromkeys(("Detail_TouringHeadlights", "Detail_TruckLamps", "Detail_DriftHeadlights"), (.88, .88, .74)),
    "Detail_TouringTaillights": (.70, .096, .081),
    "Detail_DriftVinyl": (.87, .83, .71),
    "Detail_TruckFanHousing": (.10, .12, .13),
    "Detail_CoolingFanRotor": (.56, .57, .50),
    "Detail_TruckTaillights": (.53, .077, .055),
})


def trim_box(group, label, center, size, bevel=.006):
    x, y, z = center
    w, h, d = (value / 2 for value in size)
    points = [(x + dx*w, y + dy*h, z + dz*d)
              for dz in (-1,1) for dx,dy in ((-1,-1),(1,-1),(1,1),(-1,1))]
    mesh_part(group, label, points, [
        (3,2,1,0), (4,5,6,7), (0,1,5,4), (1,2,6,5), (2,3,7,6), (3,0,4,7),
    ], bevel)


def front_splitter(group, z, width, height):
    shell(group, "Molded front splitter", [
        (z - .15, width * .93, height - .03, height, height + .005),
        (z, width, height - .025, height - .012, height),
    ], .012)


def create_touring():
    PALETTE["Body"] = (.29, .52, .27)
    shell("Body", "Rounded touring shell", [
        (-.87,.43,-.096,.127,.171), (-.76,.53,-.103,.161,.205),
        (-.54,.543,-.104,.177,.22), (.07,.50,-.108,.168,.218),
        (.51,.552,-.108,.146,.192), (.72,.50,-.113,.105,.150),
        (.855,.432,-.093,.082,.112),
    ], .042)
    shell("Detail_TouringGlass", "Wraparound saloon glazing", [
        (-.575,.334,.17,.203,.224), (-.307,.382,.177,.301,.420),
        (.048,.353,.186,.313,.420), (.382,.316,.169,.215,.221),
    ], .016)
    shell("Body_TouringCabin", "Painted floating roof", [
        (-.322,.266,.394,.419,.427), (-.240,.287,.395,.421,.437),
        (.057,.266,.397,.419,.434), (.126,.246,.386,.407,.416),
    ], .018)
    shell("Body_TouringSpoiler", "Molded trunk lip", [
        (-.883,.40,.132,.223,.232), (-.741,.42,.161,.187,.200),
    ], .012)
    front_splitter("Detail_TouringTrim", .880, .452, -.054)
    trim_box("Detail_TouringTrim", "Inset grille", (0,-.002,.861), (.40,.049,.018))
    trim_box("Detail_TouringTrim", "Rear bumper strip", (0,-.037,-.872), (.73,.066,.043), .016)
    for side in (-1, 1):
        trim_box("Detail_TouringHeadlights", "Front headlamp", (.329*side,.035,.858), (.164,.054,.032), .012)
        trim_box("Detail_TouringTaillights", "Wraparound tail light", (.307*side,.080,-.875), (.175,.056,.032), .010)
        trim_box("Detail_TouringTrim", "Rocker skirt", (.51*side,-.064,-.005), (.058,.078,.75), .015)
        trim_box("Detail_TouringTrim", "Door mirror", (.421*side,.244,.207), (.10,.071,.112), .019)


def create_rc_truck():
    PALETTE["Body"] = (.78,.49,.135)
    shell("Body", "Flared short-course truck shell", [
        (-.852,.464,-.109,.132,.171), (-.711,.587,-.101,.199,.266),
        (-.491,.585,-.101,.222,.254), (-.09,.499,-.102,.168,.218),
        (.45,.580,-.106,.211,.266), (.668,.549,-.101,.167,.226),
        (.871,.463,-.094,.124,.171),
    ], .030)
    shell("Detail_TruckGlass", "Upright pickup windows", [
        (-.32,.331,.184,.278,.309), (-.255,.37,.213,.372,.508),
        (.131,.359,.220,.406,.514), (.402,.338,.192,.254,.283),
    ], .017)
    shell("Body_TruckCab", "Short-course roof cap", [
        (-.29,.283,.465,.498,.531), (-.218,.294,.474,.517,.546),
        (.145,.275,.47,.522,.545), (.219,.251,.455,.488,.505),
    ], .021)
    for side, name in ((-1,"Body_TruckBedLeft"), (1,"Body_TruckBedRight")):
        shell(name, "Pickup bed rail", [
            (-.824,.073,.149,.275,.300), (-.69,.078,.156,.289,.307),
            (-.341,.078,.159,.299,.316), (-.284,.065,.158,.273,.291),
        ], .015).location.x = side * .406
    trim_box("Body_TruckTailgate", "Tailgate panel", (0,.198,-.853), (.816,.218,.073), .018)
    trim_box("Detail_TruckTrim", "Recessed truck bed", (0,.281,-.573), (.645,.027,.453))
    for i in range(6):
        trim_box("Detail_TruckTrim", "Stamped bed ridge", (-.291+i*.116,.299,-.574), (.019,.022,.395), .005)
    trim_box("Detail_TruckTrim", "Wide black grille", (0,.096,.874), (.461,.105,.047), .013)
    for z in (-.892,.907):
        tube("Detail_TruckTrim", "Tubular bumper", [(-.45,-.039,z),(-.36,-.058,z + .036),
                                                   (.36,-.058,z + .036),(.45,-.039,z)], .038, 10)
    for side in (-1,1):
        trim_box("Detail_TruckLamps", "Enduro headlamp", (.34*side,.105,.861), (.18,.093,.064), .012)
        trim_box("Detail_TruckTaillights", "Tail corner marker", (.397*side,.176,-.873), (.073,.069,.038), .008)
        trim_box("Detail_TruckTrim", "Mud flap", (.501*side,-.080,-.806), (.14,.14,.042), .008)
    create_truck_fan()


def create_truck_fan():
    cx, cz = 0, -.575
    housing = "Detail_TruckFanHousing"
    rotor = "Detail_CoolingFanRotor"
    trim_box(housing, "Cooling module", (cx,.324,cz), (.295,.088,.268), .015)
    tube(housing, "Circular guard", [(cx + .111*math.cos(i*math.tau/24), .385,
                                     cz + .111*math.sin(i*math.tau/24)) for i in range(25)], .011, 6)
    tube(rotor, "Motor hub", [(cx,.373,cz), (cx,.391,cz)], .031, 12)
    for i in range(3):
        angle = i * math.tau / 3
        polygon = [(cx + r*math.cos(angle + a), cz + r*math.sin(angle + a))
                   for r,a in ((.022,-.42),(.086,-.07),(.101,.25),(.098,.54),(.046,.59),(.022,.34))]
        vertices = [(x,y,z) for y in (.375,.386) for x,z in polygon]
        faces = [(0,1,2,3,4,5),(11,10,9,8,7,6)]
        faces.extend((i,(i+1)%6,(i+1)%6+6,i+6) for i in range(6))
        mesh_part(rotor, "Cooling fan blade", vertices, faces, .002)


def create_drift():
    PALETTE["Body"] = (.27,.42,.68)
    shell("Body", "Low drift coupe with flared rear quarters", [
        (-.891,.47,-.123,.066,.113), (-.747,.559,-.123,.128,.193),
        (-.474,.551,-.125,.140,.201), (-.07,.495,-.128,.109,.151),
        (.477,.54,-.125,.097,.147), (.768,.512,-.118,.076,.115),
        (.905,.418,-.112,.036,.082),
    ], .030)
    shell("Detail_DriftGlass", "Chopped fastback glazing", [
        (-.614,.312,.128,.171,.190), (-.323,.345,.152,.235,.354),
        (-.097,.321,.142,.233,.356), (.243,.301,.117,.152,.171),
    ], .016)
    shell("Body_DriftCabin", "Painted fastback roof", [
        (-.340,.228,.317,.352,.365), (-.263,.268,.326,.36,.376),
        (-.082,.255,.333,.360,.375), (.036,.204,.292,.319,.338),
    ], .016)
    shell("Body_DriftHood", "Long sculpted vented hood", [
        (.276,.368,.138,.158,.172), (.55,.38,.118,.145,.16),
        (.792,.335,.098,.106,.125),
    ], .012)
    shell("Body_DriftWing", "High drift wing", [
        (-1.008,.51,.355,.39,.398), (-.889,.51,.344,.375,.387),
        (-.765,.494,.327,.353,.365),
    ], .011)
    front_splitter("Detail_DriftTrim", .914, .482, -.083)
    trim_box("Detail_DriftTrim", "Front cooling opening", (0,-.019,.902), (.414,.059,.026))
    for side in (-1, 1):
        tube("Detail_DriftTrim", "Wing stanchion", [(.337*side,.097,-.66),(.355*side,.291,-.852),
                                                   (.353*side,.356,-.878)], .024)
        trim_box("Detail_DriftHeadlights", "Narrow projector bar", (.313*side,.020,.904), (.168,.046,.028))
        for line in range(3):
            trim_box("Detail_DriftTrim", "Hood extraction vent", (.187*side,.168 - line*.006,.437+line*.066),
                     (.172,.013,.025), .003)
        x=side*.27
        mesh_part("Detail_DriftVinyl", "Quarter panel race stripe", [
            (x-.043,.195,-.687),(x+.043,.195,-.687),(x+.038,.205,-.468),(x-.038,.205,-.468),
        ], [(1,0,3,2)])


def main():
    blend_directory, mesh_directory = map(Path, sys.argv[sys.argv.index("--") + 1:])
    blend_directory.mkdir(parents=True, exist_ok=True)
    mesh_directory.mkdir(parents=True, exist_ok=True)
    for folder, build, base_paint in (
        ("ClubTouring", create_touring, (.29,.52,.27)),
        ("ClubBuggy", create_buggy, (.76,.19,.038)),
        ("ClubRcTruck", create_rc_truck, (.78,.49,.135)),
        ("ClubDrift", create_drift, (.27,.42,.68)),
    ):
        PALETTE["Body"] = base_paint
        export_model(folder, build, blend_directory / (folder + ".blend"), mesh_directory / (folder + ".json"))


if __name__ == "__main__":
    main()
