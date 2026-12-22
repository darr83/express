#!/usr/bin/env python3
"""Generates the starting product catalogue: one JSON file per department in godot/Data/Products.

Run from the repository root:   python3 tools/generate_products.py

Everything here is fictional: brand names, products and barcodes (EAN-13 numbers in an unassigned
range with correct check digits). The catalogue is plain data; edit this table and re-run, or edit
the JSON files directly. Prices are pence. Dimensions are millimetres: width, height, depth as the
pack stands on a shelf.
"""
import colorsys
import hashlib
import json
import os

OUT = os.path.join("godot", "Data", "Products")

# package id: (width, height, depth, how many can be stacked on a shelf, units per wholesale case)
PACKAGES = {
    "can_330": (66, 115, 66, 2, 24), "can_500": (66, 168, 66, 1, 24), "can_250": (53, 135, 53, 2, 24),
    "bottle_500": (65, 220, 65, 1, 12), "bottle_750": (75, 250, 75, 1, 12), "bottle_1000": (85, 270, 85, 1, 12),
    "bottle_1500": (92, 320, 92, 1, 8), "bottle_2000": (105, 330, 105, 1, 6),
    "multican_6": (200, 120, 135, 2, 4), "multican_24": (400, 125, 270, 2, 1), "multibottle_6": (200, 225, 135, 1, 4),
    "wine": (78, 300, 78, 1, 6), "spirits": (88, 290, 88, 1, 6), "beer_bottle": (62, 230, 62, 1, 12),
    "beer_pack_4": (135, 170, 135, 2, 6), "beer_pack_12": (270, 125, 200, 2, 2),
    "bar": (150, 20, 45, 8, 24), "sweet_bag": (140, 190, 40, 1, 12), "choc_box": (220, 40, 160, 4, 6),
    "sharing_bag": (180, 230, 60, 1, 10), "multipack_bag": (260, 300, 120, 1, 8), "small_pack": (70, 100, 25, 4, 24),
    "egg_easter": (140, 220, 110, 1, 6),
    "crisps": (140, 200, 60, 1, 32), "tube": (78, 235, 78, 1, 12), "nut_bag": (130, 190, 45, 1, 12),
    "cracker_box": (230, 65, 100, 3, 12),
    "sandwich": (160, 150, 75, 1, 6), "wrap": (190, 60, 80, 2, 6), "pot": (115, 85, 115, 2, 6), "sushi": (190, 45, 130, 3, 6),
    "tin_400": (75, 110, 75, 3, 12), "tin_200": (85, 45, 85, 5, 12), "tin_large": (100, 120, 100, 2, 6),
    "pasta_bag": (140, 240, 55, 1, 12), "rice_bag": (150, 230, 60, 1, 8), "noodle": (110, 30, 130, 6, 24),
    "jar": (78, 140, 78, 2, 6), "jar_small": (65, 95, 65, 3, 6), "oil": (80, 270, 80, 1, 6), "squeezy": (70, 200, 55, 1, 8),
    "flour_bag": (110, 190, 75, 2, 6), "spice": (42, 105, 42, 2, 12), "cereal": (190, 300, 70, 1, 6),
    "bar_box": (150, 60, 130, 3, 8),
    "biscuit": (70, 70, 230, 3, 12), "biscuit_box": (200, 50, 120, 4, 8), "cake": (230, 80, 120, 2, 6),
    "loaf": (120, 120, 270, 2, 8), "bakery_pack": (200, 70, 170, 2, 8),
    "milk_1l": (75, 240, 75, 1, 12), "milk_2l": (105, 250, 105, 1, 6), "milk_4pt": (115, 265, 115, 1, 4),
    "butter": (115, 40, 65, 5, 20), "tub": (120, 75, 120, 3, 8), "cheese": (160, 35, 90, 5, 10), "yoghurt": (95, 115, 95, 2, 6),
    "yoghurt_4": (130, 75, 130, 3, 6), "cream": (70, 90, 70, 2, 12), "eggs_6": (150, 70, 105, 4, 15), "eggs_12": (295, 70, 105, 4, 8),
    "meat_tray": (200, 50, 140, 4, 6), "meat_large": (260, 80, 200, 2, 4), "bacon": (220, 20, 150, 8, 10),
    "fish_tray": (200, 40, 130, 4, 6),
    "loose": (80, 80, 80, 3, 40), "cucumber": (60, 55, 320, 4, 20), "produce_bag": (200, 130, 240, 2, 10), "produce_large": (160, 160, 160, 2, 8),
    "punnet": (115, 60, 190, 3, 12), "salad_bag": (200, 60, 260, 3, 8), "herb": (60, 200, 60, 1, 10),
    "frozen_bag": (240, 60, 320, 4, 10), "frozen_box": (250, 40, 250, 5, 10), "pizza": (300, 35, 300, 6, 8),
    "ice_cream": (180, 120, 115, 2, 6), "ready_meal": (200, 45, 150, 4, 6), "pie": (150, 50, 150, 3, 6),
    "detergent_box": (220, 250, 90, 1, 6), "detergent_bottle": (140, 260, 90, 1, 6), "spray": (95, 270, 60, 1, 8),
    "wash_up": (65, 230, 65, 1, 12), "tablet_box": (170, 180, 80, 2, 6), "bin_bags": (120, 70, 250, 4, 12),
    "roll_pack": (340, 230, 220, 1, 4), "tissues": (230, 80, 120, 3, 12), "aerosol": (55, 230, 55, 1, 12),
    "toiletry": (62, 195, 40, 1, 6), "soap": (90, 35, 60, 5, 12), "toothpaste": (190, 45, 38, 4, 12), "toothbrush": (60, 230, 22, 1, 12),
    "small_box": (90, 130, 45, 2, 6), "pads": (180, 110, 80, 2, 8),
    "nappies": (330, 240, 150, 1, 4), "wipes": (190, 65, 105, 4, 12), "pouch": (95, 150, 35, 1, 12), "formula": (130, 170, 130, 1, 6),
    "baby_clothes": (220, 30, 280, 6, 6),
    "pet_bag": (300, 450, 120, 1, 4), "pet_tin": (75, 110, 75, 3, 12), "pet_pouch_12": (200, 150, 130, 2, 4),
    "treats": (150, 220, 40, 1, 10), "litter": (300, 420, 130, 1, 3), "pet_toy": (140, 200, 60, 1, 6),
    "toy_box": (260, 300, 90, 1, 4), "game": (270, 270, 60, 3, 4), "stationery": (120, 220, 25, 1, 12), "deco": (200, 200, 120, 2, 6),
    "garden": (250, 350, 120, 1, 4),
    "clothing": (240, 35, 300, 6, 6), "socks": (120, 220, 40, 1, 10), "textile": (300, 120, 350, 2, 4),
    "kitchenware": (220, 120, 220, 2, 4), "electrical": (120, 180, 50, 1, 8), "electronics": (180, 220, 90, 1, 4),
}

# What a brand is called on its packs and in the game, where that differs from the name its product ids were
# made from. Ids never change, so stores saved before a brand was renamed still load.
RENAMED = {
    "Simply Basics": "Maple Lane Basics", "Dale Farm Creamery": "Cloverdown Dairy", "Meadowbrook": "Moorcombe",
    "Butterworth's": "Crumbleby's", "Brightside": "Zestling", "Clearwell": "Clearmere", "Dentafresh": "Pearlgrin",
    "Golden Field": "Spudsworth", "Captain Hale's": "Harbour Hale", "Sugarloaf": "Sherbet & Sons",
}

OWN = {
    "budget": ("Simply Basics", 0.68, 0.22, 0.45, 0.85),
    "standard": ("Maple Lane", 1.00, 0.31, 0.65, 1.00),
    "premium": ("Maple Lane Reserve", 1.38, 0.37, 0.90, 0.55),
}
BRANDED = (1.22, 0.24, 0.78, 0.90)   # price factor, margin, quality, demand factor

# Department: id, display name, storage, default shelf life (days), margin adjustment, fictional brands, subgroups.
# Subgroup line: "Subgroup | Item name | package:size:standard price,... | options"
#   options: life=<days> demand=<x> storage=<Ambient|Chilled|Frozen> age tiers=<letters b s p r> (default s r)
#   tiers: b budget own-brand, s standard own-brand, p premium own-brand, r one branded, R two branded
DEPARTMENTS = [
("soft_drinks", "Soft Drinks", "Ambient", 270, 0.0, ["Fizzco", "Brightside", "Kestrel Springs"], """
Cola|Cola|can_330:330 ml:80,bottle_500:500 ml:150,bottle_2000:2 L:205|demand=1.8 tiers=bsR
Diet Cola|Diet Cola|can_330:330 ml:80,bottle_2000:2 L:205|demand=1.4 tiers=sR
Lemonade|Lemonade|bottle_2000:2 L:120,can_330:330 ml:70|demand=1.0 tiers=bsr
Orangeade|Orangeade|bottle_2000:2 L:125|demand=0.7
Fizzy Fruit Drinks|Sparkling Tropical|bottle_500:500 ml:140,bottle_2000:2 L:190|demand=0.8
Energy Drinks|Energy Drink|can_250:250 ml:135,can_500:500 ml:165|demand=1.3 tiers=bsR
Sports Drinks|Sports Drink Orange|bottle_500:500 ml:140|demand=0.8
Tonic Water|Indian Tonic Water|bottle_1000:1 L:110|demand=0.5 tiers=spr
Mixers|Ginger Ale|bottle_1000:1 L:110|demand=0.4
Iced Tea|Peach Iced Tea|bottle_500:500 ml:150|demand=0.5
Flavoured Water|Strawberry Flavoured Water|bottle_1000:1 L:95|demand=0.7
Bottled Water|Mineral Water|bottle_500:500 ml:70,bottle_2000:2 L:95|demand=1.5 tiers=bsr
Still Water|Still Spring Water|bottle_1500:1.5 L:85|demand=1.0
Sparkling Water|Sparkling Spring Water|bottle_1500:1.5 L:85|demand=0.7
Small Bottled Drinks|Apple Juice Drink|bottle_500:330 ml:110|demand=0.6
Large Bottled Drinks|Orange Squash|bottle_1500:1.5 L:175|demand=0.9 tiers=bsr
Multipack Cans|Cola Cans|multican_6:6 × 330 ml:395,multican_24:24 × 330 ml:1050|demand=1.1 tiers=sR
Multipack Bottles|Mineral Water Bottles|multibottle_6:6 × 500 ml:260|demand=0.9
"""),
("alcohol", "Alcohol", "Ambient", 365, 0.02, ["Harrowgate Brewery", "Vineyard Row", "Old Tannery"], """
Lager|Premium Lager|beer_pack_4:4 × 440 ml:525,beer_pack_12:12 × 330 ml:1150|demand=1.4 age tiers=sR
Ale|Golden Ale|beer_bottle:500 ml:215|demand=0.7 age
Cider|Apple Cider|beer_pack_4:4 × 440 ml:500,beer_bottle:500 ml:225|demand=0.9 age
Stout|Dry Stout|beer_pack_4:4 × 440 ml:575|demand=0.5 age
Red Wine|Merlot|wine:75 cl:750|demand=1.0 age tiers=bspr
White Wine|Sauvignon Blanc|wine:75 cl:750|demand=1.0 age tiers=bspr
Rosé Wine|Rosé|wine:75 cl:725|demand=0.6 age
Sparkling Wine|Prosecco|wine:75 cl:850|demand=0.7 age tiers=spr
Champagne|Champagne Brut|wine:75 cl:2400|demand=0.2 age tiers=pr
Spirits|London Dry Gin|spirits:70 cl:1650|demand=0.6 age tiers=bsr
Spirits|Blended Whisky|spirits:70 cl:1750|demand=0.5 age tiers=sr
Spirits|Vodka|spirits:70 cl:1600|demand=0.5 age tiers=bsr
Ready-to-Drink Alcoholic Beverages|Gin and Tonic|can_250:250 ml:200|demand=0.6 age
"""),
("confectionery", "Confectionery", "Ambient", 240, 0.03, ["Cocoa Yard", "Sugarloaf", "Pemberton's"], """
Chocolate Bars|Milk Chocolate Bar|bar:110 g:135|demand=1.6 tiers=bsR
Chocolate Bars|Dark Chocolate Bar|bar:100 g:150|demand=0.8 tiers=spr
Chocolate Boxes|Assorted Chocolates|choc_box:200 g:550|demand=0.5 tiers=spr
Sharing Bags|Chocolate Buttons Sharing Bag|sharing_bag:150 g:225|demand=1.0
Chocolate Multipacks|Caramel Bars|multipack_bag:4 pack:195|demand=0.9 tiers=bsr
Sweets|Fruit Chews|sweet_bag:150 g:125|demand=0.9
Gums and Mints|Peppermints|small_pack:40 g:75|demand=1.0
Gums and Mints|Spearmint Chewing Gum|small_pack:10 pieces:70|demand=1.1 tiers=r
Boiled Sweets|Fruit Drops|sweet_bag:200 g:115|demand=0.4
Jelly Sweets|Jelly Babies|sweet_bag:190 g:135|demand=0.9 tiers=bsr
Liquorice|Liquorice Allsorts|sweet_bag:190 g:135|demand=0.3
Seasonal Confectionery|Chocolate Coins|sweet_bag:100 g:150|demand=0.2
Easter Eggs|Milk Chocolate Easter Egg|egg_easter:200 g:400|demand=0.1 tiers=spr
Christmas Chocolates|Christmas Selection Box|choc_box:180 g:300|demand=0.1
"""),
("crisps_snacks", "Crisps and Snacks", "Ambient", 120, 0.03, ["Crunchwell", "Saltmarsh", "Golden Field"], """
Crisps|Ready Salted Crisps|crisps:150 g:150|demand=1.4 tiers=bsR
Crisps|Cheese and Onion Crisps|crisps:150 g:150|demand=1.3 tiers=sr
Crisps|Salt and Vinegar Crisps|crisps:150 g:150|demand=1.2 tiers=sr
Tortilla Chips|Lightly Salted Tortilla Chips|crisps:200 g:125|demand=0.8
Popcorn|Sweet and Salty Popcorn|crisps:90 g:150|demand=0.6
Nuts|Salted Peanuts|nut_bag:200 g:120|demand=0.7 tiers=bsr
Nuts|Roasted Cashews|nut_bag:150 g:250|demand=0.4 tiers=sp
Pretzels|Salted Pretzels|crisps:175 g:110|demand=0.3
Savoury Snacks|Cheese Puffs|crisps:120 g:135|demand=0.8
Crackers|Stacked Potato Snacks|tube:165 g:225|demand=0.8 tiers=sr
Rice Cakes|Lightly Salted Rice Cakes|tube:130 g:110|demand=0.4
Snack Multipacks|Variety Crisps|multipack_bag:6 pack:195,multipack_bag:12 pack:325|demand=1.2 tiers=bsr
"""),
("food_to_go", "Sandwiches and Food to Go", "Chilled", 2, 0.06, ["Lunchbox & Co", "Deli Street"], """
Cheese Sandwiches|Cheese and Onion Sandwich|sandwich:1 pack:260|demand=1.0
Ham Sandwiches|Ham and Cheese Sandwich|sandwich:1 pack:285|demand=1.1
Chicken Sandwiches|Chicken Salad Sandwich|sandwich:1 pack:310|demand=1.3 tiers=spr
Egg Sandwiches|Egg and Cress Sandwich|sandwich:1 pack:240|demand=0.9
Tuna Sandwiches|Tuna and Sweetcorn Sandwich|sandwich:1 pack:275|demand=0.9
Vegan Sandwiches|Falafel and Houmous Sandwich|sandwich:1 pack:300|demand=0.4
Wraps|Chicken Caesar Wrap|wrap:1 pack:325|demand=0.9
Sub Rolls|Meatball Sub Roll|wrap:1 pack:350|demand=0.5
Baguettes|Ham Salad Baguette|wrap:1 pack:340|demand=0.6
Pasta Pots|Tomato and Basil Pasta Pot|pot:300 g:275|demand=0.6 life=3
Salad Pots|Chicken and Bacon Salad|pot:250 g:325|demand=0.5 life=3
Sushi|Sushi Selection|sushi:8 pieces:375|demand=0.4
Snack Pots|Fruit Pot|pot:150 g:175|demand=0.5 life=3
Meal Deals|Meal Deal Snack Egg|pot:2 pack:120|demand=0.4 life=4
"""),
("tinned_food", "Tinned Food", "Ambient", 720, 0.0, ["Larder & Vale", "Tinsmith's"], """
Tinned Vegetables|Sweetcorn|tin_200:200 g:75|demand=0.8 tiers=bsr
Tinned Vegetables|Garden Peas|tin_400:300 g:65|demand=0.6 tiers=bs
Tinned Tomatoes|Chopped Tomatoes|tin_400:400 g:65|demand=1.4 tiers=bspr
Tinned Beans|Red Kidney Beans|tin_400:400 g:70|demand=0.7
Baked Beans|Baked Beans|tin_400:410 g:80,multican_6:4 × 410 g:275|demand=1.6 tiers=bsR
Tinned Soup|Cream of Tomato Soup|tin_400:400 g:110|demand=1.2 tiers=bsr
Tinned Soup|Chicken Soup|tin_400:400 g:115|demand=0.9 tiers=sr
Tinned Fruit|Peach Slices|tin_400:410 g:95|demand=0.5
Tinned Meat|Corned Beef|tin_200:340 g:260|demand=0.4
Tinned Fish|Tuna Chunks|tin_200:145 g:110,multican_6:4 × 145 g:395|demand=1.2 tiers=bsr
Tinned Fish|Sardines in Tomato Sauce|tin_200:120 g:85|demand=0.4
Tinned Pulses|Chickpeas|tin_400:400 g:70|demand=0.6
Tinned Potatoes|New Potatoes|tin_400:560 g:75|demand=0.3
Tinned Meals|Spaghetti Hoops|tin_400:400 g:80|demand=0.7 tiers=bsr
Tinned Meals|Chilli Con Carne|tin_400:392 g:175|demand=0.4
"""),
("ambient_grocery", "Ambient Grocery", "Ambient", 365, 0.0, ["Larder & Vale", "Casa Tavola", "Morning Mill"], """
Pasta|Spaghetti|pasta_bag:500 g:85|demand=1.2 tiers=bspr
Pasta|Penne|pasta_bag:500 g:85|demand=1.2 tiers=bsr
Rice|Long Grain Rice|rice_bag:1 kg:165|demand=1.0 tiers=bsr
Rice|Basmati Rice|rice_bag:1 kg:225|demand=0.8 tiers=spr
Noodles|Instant Noodles Chicken|noodle:85 g:55|demand=1.0 tiers=br
Cooking Sauces|Tikka Masala Sauce|jar:450 g:175|demand=0.9
Pasta Sauces|Bolognese Sauce|jar:500 g:165|demand=1.1 tiers=bsr
Cooking Oils|Sunflower Oil|oil:1 L:210|demand=0.8 tiers=bs
Cooking Oils|Olive Oil|oil:500 ml:475|demand=0.6 tiers=spr
Vinegar|Malt Vinegar|squeezy:284 ml:85|demand=0.3
Flour|Plain Flour|flour_bag:1.5 kg:95|demand=0.6 tiers=bsr
Sugar|Granulated Sugar|flour_bag:1 kg:115|demand=0.9 tiers=sr
Baking Ingredients|Baking Powder|jar_small:170 g:125|demand=0.2
Herbs and Spices|Mixed Herbs|spice:18 g:95|demand=0.4
Herbs and Spices|Ground Black Pepper|spice:45 g:120|demand=0.4 tiers=sr
Condiments|Brown Sauce|squeezy:425 g:185|demand=0.5
Mayonnaise|Real Mayonnaise|squeezy:400 g:210|demand=0.8 tiers=bsr
Ketchup|Tomato Ketchup|squeezy:460 g:195|demand=1.0 tiers=bsr
Pickles|Pickled Onions|jar:440 g:135|demand=0.2
Jams|Strawberry Jam|jar:454 g:150|demand=0.6 tiers=bspr
Honey|Clear Honey|squeezy:340 g:260|demand=0.5
Peanut Butter|Smooth Peanut Butter|jar:340 g:195|demand=0.6
Cereals|Corn Flakes|cereal:500 g:175|demand=1.2 tiers=bsr
Cereals|Wheat Biscuits|cereal:24 pack:260|demand=1.1 tiers=sr
Cereals|Chocolate Hoops|cereal:375 g:220|demand=0.9 tiers=sr
Porridge|Porridge Oats|flour_bag:1 kg:135|demand=0.7 tiers=bsr
Breakfast Bars|Oat and Honey Cereal Bars|bar_box:5 pack:185|demand=0.6
"""),
("biscuits_bakery", "Biscuits and Bakery", "Ambient", 150, 0.02, ["Butterworth's", "Mill Road Bakery"], """
Chocolate Biscuits|Milk Chocolate Digestives|biscuit:266 g:150|demand=1.3 tiers=bsr
Digestives|Digestive Biscuits|biscuit:400 g:95|demand=1.0 tiers=bsr
Cream Biscuits|Custard Creams|biscuit:300 g:80|demand=0.8 tiers=bs
Shortbread|All Butter Shortbread Fingers|biscuit_box:160 g:150|demand=0.5 tiers=sp
Cookies|Chocolate Chip Cookies|biscuit:200 g:125|demand=1.0 tiers=spr
Crackers|Cream Crackers|cracker_box:300 g:95|demand=0.6
Cakes|Victoria Sponge|cake:1 cake:275|demand=0.5 life=7
Cakes|Mini Chocolate Rolls|cake:10 pack:175|demand=0.7 life=60
Sliced Bread|Medium Sliced Bread|loaf:800 g:110|demand=1.8 life=5 tiers=bsr
Wholemeal Bread|Wholemeal Medium Bread|loaf:800 g:115|demand=1.2 life=5 tiers=sr
White Bread|Thick White Bread|loaf:800 g:115|demand=1.4 life=5 tiers=sr
Rolls|Soft White Rolls|bakery_pack:6 pack:95|demand=0.9 life=4
Bagels|Plain Bagels|bakery_pack:5 pack:140|demand=0.5 life=6
Crumpets|Crumpets|bakery_pack:6 pack:75|demand=0.7 life=6
Muffins|English Muffins|bakery_pack:4 pack:85|demand=0.4 life=6
Croissants|All Butter Croissants|bakery_pack:4 pack:185|demand=0.6 life=4
Pastries|Pains au Chocolat|bakery_pack:4 pack:200|demand=0.5 life=4
"""),
("dairy_eggs", "Dairy and Eggs", "Chilled", 10, 0.0, ["Meadowbrook", "Dale Farm Creamery"], """
Whole Milk|Whole Milk|milk_1l:1 pint:75,milk_2l:2 pints:125,milk_4pt:4 pints:165|demand=1.4 tiers=s
Semi-Skimmed Milk|Semi-Skimmed Milk|milk_1l:1 pint:75,milk_2l:2 pints:125,milk_4pt:4 pints:165|demand=2.2 tiers=sr
Skimmed Milk|Skimmed Milk|milk_2l:2 pints:125,milk_4pt:4 pints:165|demand=0.8 tiers=s
Alternative Milk|Oat Drink|milk_1l:1 L:185|demand=0.6 life=30 tiers=sr
Butter|Salted Butter|butter:250 g:215|demand=1.2 life=45 tiers=bspr
Margarine|Sunflower Spread|tub:500 g:165|demand=0.8 life=60
Cheese|Red Leicester|cheese:350 g:310|demand=0.6 life=40
Cheddar|Mature Cheddar|cheese:350 g:325|demand=1.5 life=40 tiers=bspr
Soft Cheese|Soft Cheese|tub:200 g:135|demand=0.6 life=30
Cottage Cheese|Cottage Cheese|tub:300 g:125|demand=0.3 life=14
Yoghurt|Strawberry Yoghurts|yoghurt_4:4 × 125 g:165|demand=1.0 life=18 tiers=bsr
Greek Yoghurt|Greek Style Yoghurt|yoghurt:500 g:165|demand=0.7 life=18 tiers=spr
Desserts|Chocolate Mousse|yoghurt_4:4 × 60 g:120|demand=0.5 life=14
Cream|Double Cream|cream:300 ml:145|demand=0.5 life=10
Eggs|Free Range Eggs|eggs_6:6 pack:175,eggs_12:12 pack:310|demand=1.5 life=24 tiers=bspr
"""),
("fresh_meat", "Fresh Meat and Poultry", "Chilled", 7, 0.02, ["Greenacre Farms", "Butcher's Row"], """
Beef|Beef Roasting Joint|meat_large:900 g:1050|demand=0.4 tiers=sp
Minced Beef|Beef Mince 12% Fat|meat_tray:500 g:365|demand=1.4 tiers=bsp
Steaks|Sirloin Steak|meat_tray:225 g:525|demand=0.6 tiers=spr
Pork|Pork Loin Steaks|meat_tray:450 g:375|demand=0.6
Sausages|Pork Sausages|meat_tray:8 pack:235|demand=1.3 tiers=bspr
Bacon|Smoked Back Bacon|bacon:300 g:250|demand=1.4 tiers=bsr
Lamb|Lamb Chops|meat_tray:400 g:625|demand=0.3
Chicken|Chicken Breast Fillets|meat_tray:650 g:475|demand=1.8 tiers=bsp
Chicken|Whole Chicken|meat_large:1.5 kg:450|demand=0.9 tiers=sp
Turkey|Turkey Breast Steaks|meat_tray:400 g:360|demand=0.4
Duck|Duck Breast Fillets|meat_tray:2 pack:625|demand=0.1 tiers=p
Meat Alternatives|Meat-Free Mince|meat_tray:350 g:250|demand=0.4 life=14 tiers=sr
"""),
("fresh_fish", "Fresh Fish", "Chilled", 5, 0.03, ["Harbour & Quay"], """
Salmon|Salmon Fillets|fish_tray:2 pack:475|demand=1.0 tiers=spr
Cod|Cod Fillets|fish_tray:2 pack:425|demand=0.7
Haddock|Haddock Fillets|fish_tray:2 pack:425|demand=0.5
Tuna|Tuna Steaks|fish_tray:2 pack:450|demand=0.3
Prawns|Cooked King Prawns|fish_tray:150 g:325|demand=0.6 tiers=spr
White Fish|White Fish Fillets|fish_tray:400 g:300|demand=0.4 tiers=bs
Smoked Fish|Smoked Salmon|fish_tray:100 g:375|demand=0.5 life=12 tiers=spr
Prepared Fish|Breaded Fish Cakes|fish_tray:2 pack:225|demand=0.5
Fish Alternatives|Plant-Based Fishless Fingers|fish_tray:8 pack:275|demand=0.1 life=14 tiers=r
"""),
("fruit_veg", "Fruit and Vegetables", "Ambient", 6, 0.04, ["Orchard Lane"], """
Apples|Gala Apples|produce_bag:6 pack:185|demand=1.2 life=14 tiers=bsp
Bananas|Bananas|produce_bag:5 pack:95|demand=2.0 life=6 tiers=s
Oranges|Easy Peelers|produce_bag:600 g:175|demand=1.0 life=12
Grapes|Red Seedless Grapes|punnet:500 g:235|demand=0.9 life=6 storage=Chilled
Berries|Strawberries|punnet:400 g:265|demand=1.0 life=4 storage=Chilled tiers=sp
Berries|Blueberries|punnet:150 g:215|demand=0.7 life=6 storage=Chilled
Pears|Conference Pears|produce_bag:4 pack:175|demand=0.4 life=10
Melons|Galia Melon|produce_large:1 each:200|demand=0.3 life=8
Exotic Fruit|Mango|loose:1 each:110|demand=0.3 life=7
Potatoes|White Potatoes|produce_bag:2 kg:165|demand=1.5 life=14 tiers=bs
Potatoes|Baking Potatoes|produce_bag:4 pack:95|demand=0.7 life=14
Carrots|Carrots|produce_bag:1 kg:65|demand=1.2 life=12 tiers=bs
Onions|Brown Onions|produce_bag:1 kg:95|demand=1.2 life=21 tiers=bs
Tomatoes|Salad Tomatoes|punnet:6 pack:95|demand=1.1 life=7
Peppers|Mixed Peppers|produce_bag:3 pack:165|demand=0.8 life=8
Lettuce|Iceberg Lettuce|produce_large:1 each:85|demand=0.8 life=6 storage=Chilled
Broccoli|Broccoli|produce_large:350 g:80|demand=0.9 life=6
Cauliflower|Cauliflower|produce_large:1 each:115|demand=0.5 life=7
Cucumber|Cucumber|cucumber:1 each:75|demand=1.0 life=7
Mushrooms|Closed Cup Mushrooms|punnet:300 g:105|demand=0.8 life=5 storage=Chilled
Salad Bags|Mixed Leaf Salad|salad_bag:120 g:115|demand=0.7 life=4 storage=Chilled
Fresh Herbs|Fresh Coriander|herb:30 g:70|demand=0.3 life=5 storage=Chilled
"""),
("frozen", "Frozen Food", "Frozen", 365, 0.0, ["Frostfield", "Captain Hale's", "Polar Kitchen"], """
Frozen Vegetables|Garden Peas|frozen_bag:1 kg:150|demand=1.1 tiers=bsr
Frozen Vegetables|Mixed Vegetables|frozen_bag:1 kg:135|demand=0.7 tiers=bs
Frozen Chips|Oven Chips|frozen_bag:1.5 kg:225|demand=1.4 tiers=bsr
Frozen Potatoes|Potato Waffles|frozen_box:10 pack:175|demand=0.8
Frozen Pizza|Margherita Pizza|pizza:1 pizza:225|demand=1.3 tiers=bsR
Frozen Pizza|Pepperoni Pizza|pizza:1 pizza:275|demand=1.2 tiers=sr
Frozen Meat|Beef Burgers|frozen_box:8 pack:325|demand=0.7
Frozen Fish|Fish Fingers|frozen_box:10 pack:215|demand=1.2 tiers=bsr
Frozen Fish|Battered Cod Fillets|frozen_box:4 pack:375|demand=0.6 tiers=sr
Frozen Chicken|Chicken Nuggets|frozen_bag:450 g:250|demand=1.0 tiers=bsr
Frozen Ready Meals|Lasagne|frozen_box:400 g:225|demand=0.8 tiers=bsr
Frozen Ready Meals|Chicken Curry with Rice|frozen_box:400 g:225|demand=0.7
Frozen Desserts|Apple Pie|frozen_box:550 g:250|demand=0.4
Ice Cream|Vanilla Ice Cream|ice_cream:2 L:250|demand=1.0 tiers=bspr
Ice Cream|Chocolate Ice Cream Sticks|frozen_box:4 pack:325|demand=0.8 tiers=sr
Frozen Fruit|Frozen Summer Fruits|frozen_bag:500 g:265|demand=0.4
Frozen Bakery|Garlic Baguettes|frozen_bag:2 pack:110|demand=0.6
Frozen Vegetarian Food|Vegetable Burgers|frozen_box:4 pack:215|demand=0.4 tiers=sr
"""),
("chilled_meals", "Chilled Ready Meals", "Chilled", 6, 0.05, ["Kitchen Table", "Trattoria Verde"], """
Pasta Meals|Macaroni Cheese|ready_meal:400 g:300|demand=0.8 tiers=bsp
Indian Ready Meals|Chicken Tikka Masala with Rice|ready_meal:400 g:350|demand=1.0 tiers=spr
Chinese Ready Meals|Sweet and Sour Chicken with Rice|ready_meal:400 g:350|demand=0.8
Italian Ready Meals|Beef Lasagne|ready_meal:400 g:325|demand=1.0 tiers=bspr
Traditional British Meals|Cottage Pie|ready_meal:400 g:300|demand=0.8 tiers=bsp
Pies|Steak and Ale Pie|pie:200 g:225|demand=0.6
Quiches|Quiche Lorraine|pie:400 g:275|demand=0.5
Pizza|Fresh Stonebaked Pepperoni Pizza|pizza:1 pizza:375|demand=0.9 tiers=spr
Prepared Vegetables|Vegetable Stir Fry|salad_bag:320 g:135|demand=0.5 life=4
Prepared Salads|Coleslaw|tub:300 g:115|demand=0.6 life=7
Side Dishes|Garlic Bread Slices|ready_meal:4 pack:150|demand=0.5
Vegetarian Meals|Vegetable Lasagne|ready_meal:400 g:300|demand=0.4
Vegan Meals|Chickpea Curry with Rice|ready_meal:400 g:325|demand=0.3
"""),
("household", "Household and Cleaning", "Ambient", 1095, 0.02, ["Sparkleworks", "Homefold", "Brightwash"], """
Washing Powder|Bio Washing Powder|detergent_box:40 washes:650|demand=0.5 tiers=bsr
Laundry Liquid|Non-Bio Laundry Liquid|detergent_bottle:30 washes:500|demand=0.7 tiers=bsr
Fabric Conditioner|Fabric Conditioner Spring Fresh|detergent_bottle:42 washes:275|demand=0.6
Washing Capsules|Laundry Capsules|tablet_box:30 washes:750|demand=0.6 tiers=sr
Washing Up Liquid|Washing Up Liquid Original|wash_up:500 ml:110|demand=1.0 tiers=bsr
Dishwasher Tablets|All in One Dishwasher Tablets|tablet_box:30 pack:500|demand=0.6 tiers=sr
Surface Cleaners|Antibacterial Surface Spray|spray:500 ml:135|demand=0.7 tiers=bsr
Bathroom Cleaners|Bathroom Cleaner Spray|spray:500 ml:150|demand=0.4
Toilet Cleaners|Thick Bleach|wash_up:750 ml:85|demand=0.7 tiers=bs
Bin Bags|Refuse Sacks|bin_bags:20 pack:175|demand=0.5
Kitchen Roll|Kitchen Towels|roll_pack:2 rolls:225|demand=0.8 tiers=bsr
Toilet Roll|Toilet Tissue|roll_pack:9 rolls:425|demand=1.4 tiers=bspr
Tissues|Facial Tissues|tissues:1 box:120|demand=0.6
Air Fresheners|Air Freshener Linen|aerosol:300 ml:115|demand=0.4
"""),
("personal_care", "Personal Care", "Ambient", 1095, 0.04, ["Clearwell", "Sterling & Sage", "Dentafresh"], """
Shampoo|Everyday Shampoo|toiletry:400 ml:175|demand=0.8 tiers=bsR
Conditioner|Everyday Conditioner|toiletry:400 ml:175|demand=0.6 tiers=sr
Shower Gel|Shower Gel Ocean|toiletry:250 ml:120|demand=0.9 tiers=bsr
Soap|Hand Soap Bars|soap:4 pack:135|demand=0.4
Soap|Liquid Hand Wash|toiletry:250 ml:95|demand=0.7 tiers=bs
Deodorant|Antiperspirant Deodorant|aerosol:150 ml:215|demand=0.9 tiers=sR
Toothpaste|Whitening Toothpaste|toothpaste:75 ml:185|demand=1.0 tiers=bsr
Toothbrushes|Medium Toothbrush|toothbrush:1 each:150|demand=0.4
Mouthwash|Fresh Mint Mouthwash|toiletry:500 ml:215|demand=0.4
Shaving Products|Shaving Gel|aerosol:200 ml:225|demand=0.3
Skincare|Moisturising Cream|small_box:50 ml:350|demand=0.3 tiers=spr
Hair Styling|Hairspray Firm Hold|aerosol:250 ml:225|demand=0.2
Feminine Hygiene|Ultra Towels|pads:14 pack:165|demand=0.6
Men's Grooming|Disposable Razors|pads:5 pack:215|demand=0.3
"""),
("baby", "Baby", "Ambient", 540, 0.03, ["Little Acorn", "Snugglebug"], """
Nappies|Nappies Size 4|nappies:44 pack:650|demand=0.7 tiers=bsr
Baby Wipes|Fragrance Free Baby Wipes|wipes:64 pack:85|demand=0.9 tiers=bsr
Baby Food|Apple and Pear Puree Pouch|pouch:70 g:95|demand=0.5
Baby Food|Vegetable Bake Baby Meal|jar_small:130 g:110|demand=0.4 tiers=r
Baby Milk|First Infant Milk|formula:800 g:1150|demand=0.4 tiers=r
Baby Snacks|Carrot Puffs|crisps:20 g:70|demand=0.3
Baby Toiletries|Baby Bath|toiletry:300 ml:165|demand=0.2
Baby Clothing|Baby Sleepsuits|baby_clothes:3 pack:700|demand=0.1 tiers=s
Baby Accessories|Baby Bottle|small_box:260 ml:450|demand=0.1
"""),
("pet", "Pet Food and Accessories", "Ambient", 540, 0.03, ["Waggington's", "Whiskerfield"], """
Dry Dog Food|Complete Dry Dog Food Chicken|pet_bag:2.5 kg:575|demand=0.5 tiers=bsr
Wet Dog Food|Dog Food in Jelly|pet_tin:400 g:85,pet_pouch_12:12 × 100 g:425|demand=0.7 tiers=bsr
Dog Treats|Dog Dental Sticks|treats:7 pack:200|demand=0.5
Dry Cat Food|Complete Dry Cat Food|pet_bag:2 kg:525|demand=0.5 tiers=sr
Wet Cat Food|Cat Food Pouches in Gravy|pet_pouch_12:12 × 100 g:400|demand=1.0 tiers=bsR
Cat Treats|Cat Treats Salmon|treats:60 g:135|demand=0.4
Cat Litter|Clumping Cat Litter|litter:10 L:400|demand=0.4
Small Animal Food|Rabbit Nuggets|pet_bag:1.5 kg:375|demand=0.1 tiers=r
Bird Food|Wild Bird Seed|pet_bag:2 kg:325|demand=0.2
Pet Accessories|Rope Dog Toy|pet_toy:1 each:300|demand=0.1
"""),
("toys_seasonal", "Toys and Seasonal", "Ambient", 3650, 0.08, ["Playmoor", "Festive Lane"], """
Children's Toys|Building Bricks Set|toy_box:1 set:1200|demand=0.2 tiers=sr
Children's Toys|Soft Toy Bear|toy_box:1 each:800|demand=0.15 tiers=s
Games|Family Board Game|game:1 game:1500|demand=0.12
Outdoor Toys|Football|toy_box:size 5:700|demand=0.12
Stationery|Ballpoint Pens|stationery:10 pack:150|demand=0.4 tiers=bs
Stationery|A4 Notebook|stationery:1 each:175|demand=0.3
Christmas Decorations|Christmas Baubles|deco:12 pack:400|demand=0.05
Christmas Gifts|Christmas Crackers|deco:6 pack:600|demand=0.05
Easter Products|Easter Egg Hunt Kit|deco:1 kit:300|demand=0.03
Halloween Products|Halloween Decoration Pack|deco:1 pack:300|demand=0.03
Summer Products|Disposable Barbecue|garden:1 each:350|demand=0.1
Garden Products|Multi-Purpose Compost|garden:20 L:400|demand=0.1
"""),
("clothing_gm", "Clothing and General Merchandise", "Ambient", 3650, 0.10, ["Harbour & Thread", "Voltline"], """
Men's Clothing|Men's Crew Neck T-Shirt|clothing:1 each:600|demand=0.15
Women's Clothing|Women's Leggings|clothing:1 each:800|demand=0.15
Children's Clothing|Kids' Joggers|clothing:1 each:700|demand=0.12
Socks|Ankle Socks|socks:5 pack:500|demand=0.3
Underwear|Cotton Briefs|socks:3 pack:600|demand=0.2
School Uniform|School Polo Shirts|clothing:2 pack:550|demand=0.1
Household Textiles|Bath Towel|textile:1 each:700|demand=0.15
Kitchenware|Non-Stick Frying Pan|kitchenware:24 cm:1000|demand=0.1
Kitchenware|Mugs|kitchenware:4 pack:600|demand=0.1
Electrical Accessories|AA Batteries|electrical:8 pack:450|demand=0.5 tiers=bsr
Electrical Accessories|Phone Charging Cable|electrical:1 m:500|demand=0.3 tiers=sr
Small Electronics|Wireless Earphones|electronics:1 pair:1800|demand=0.08 tiers=r
Small Electronics|Kettle|electronics:1.7 L:1500|demand=0.06
"""),
]


def ean13(sequence):
    body = "509999" + f"{sequence:06d}"          # fictional range
    total = sum(int(c) * (3 if i % 2 else 1) for i, c in enumerate(body))
    return body + str((10 - total % 10) % 10)


def colour(key, tier):
    h = int(hashlib.md5(key.encode()).hexdigest()[:6], 16) / 0xFFFFFF
    s, v = {"budget": (0.18, 0.95), "standard": (0.60, 0.85), "premium": (0.55, 0.38), "branded": (0.78, 0.80)}[tier]
    r, g, b = colorsys.hsv_to_rgb(h, s, v)
    return "#%02x%02x%02x" % (int(r * 255), int(g * 255), int(b * 255))


def slug(text):
    out = "".join(c.lower() if c.isalnum() else "_" for c in text)
    while "__" in out:
        out = out.replace("__", "_")
    return out.strip("_")


def round_price(pence):
    pence = max(5, int(round(pence / 5.0)) * 5)
    return pence


def main():
    os.makedirs(OUT, exist_ok=True)
    for name in os.listdir(OUT):
        if name.endswith(".json"):
            os.remove(os.path.join(OUT, name))
    sequence = 1
    total = 0
    seen = set()
    for order, (dep_id, dep_name, storage, life, margin_adj, brands, table) in enumerate(DEPARTMENTS):
        products = []
        subgroups = []
        row = 0
        for line in table.strip().splitlines():
            parts = [p.strip() for p in line.split("|")]
            subgroup, item, variants = parts[0], parts[1], parts[2]
            options = dict(o.split("=") if "=" in o else (o, "1") for o in (parts[3].split() if len(parts) > 3 else []))
            if subgroup not in subgroups:
                subgroups.append(subgroup)
            tiers = options.get("tiers", "sr")
            chosen = []
            for letter in tiers:
                if letter == "b": chosen.append(("budget", OWN["budget"][0]))
                elif letter == "s": chosen.append(("standard", OWN["standard"][0]))
                elif letter == "p": chosen.append(("premium", OWN["premium"][0]))
                elif letter == "r": chosen.append(("branded", brands[row % len(brands)]))
                elif letter == "R":
                    chosen.append(("branded", brands[row % len(brands)]))
                    chosen.append(("branded", brands[(row + 1) % len(brands)]))
            row += 1
            for tier, brand in chosen:
                factor, margin, quality, demand_factor = BRANDED if tier == "branded" else OWN[tier][1:]
                line_id = slug(f"{brand}_{item}")
                for v, variant in enumerate(variants.split(",")):
                    package, size, price = variant.split(":")
                    w, h, d, stack, case = PACKAGES[package]
                    rrp = round_price(int(price) * factor)
                    cost = max(1, int(round(rrp * (1 - margin - margin_adj))))
                    pid = slug(f"{brand}_{item}_{size}")
                    if pid in seen:
                        raise SystemExit(f"duplicate product id {pid}")
                    seen.add(pid)
                    product = {
                        "id": pid, "line": line_id, "name": f"{RENAMED.get(brand, brand)} {item}", "brand": RENAMED.get(brand, brand), "tier": tier,
                        "subgroup": subgroup, "package": package, "size": size, "dims": [w, h, d], "stack": stack,
                        "case": case, "cost": cost, "rrp": rrp, "life": int(options.get("life", life)),
                        "demand": round(float(options.get("demand", 0.5)) * demand_factor * (0.8 if v else 1.0), 3),
                        "quality": quality, "barcode": ean13(sequence), "color": colour(line_id, tier),
                    }
                    if "storage" in options: product["storage"] = options["storage"]
                    if "age" in options: product["age"] = True
                    products.append(product)
                    sequence += 1
        data = {"department": dep_id, "name": dep_name, "order": order + 1, "storage": storage, "subgroups": subgroups, "products": products}
        with open(os.path.join(OUT, f"{dep_id}.json"), "w", encoding="utf-8") as f:
            f.write("{\n")
            for key in ("department", "name", "order", "storage", "subgroups"):
                f.write(f'  "{key}": {json.dumps(data[key], ensure_ascii=False)},\n')
            f.write('  "products": [\n')
            f.write(",\n".join("    " + json.dumps(p, ensure_ascii=False) for p in products))
            f.write("\n  ]\n}\n")
        total += len(products)
        print(f"{dep_name}: {len(subgroups)} subgroups, {len(products)} products")
    print(f"total {total} products")


if __name__ == "__main__":
    main()
