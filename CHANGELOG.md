## [3.1.1](https://github.com/JellyUX/Homepage/compare/v3.1.0...v3.1.1) (2026-12-12)

### Bug Fixes

* **cards:** keep a card menu on screen once the watchlist entry is added ([48198f8](https://github.com/JellyUX/Homepage/commit/48198f869a718eae3dc390acdd49a254e6bf893e))
* **home:** keep Jellyfin Enhanced from treating every section as Next Up ([b47112e](https://github.com/JellyUX/Homepage/commit/b47112eaadb62d8a415624e0762a13913cddfcaa))
* **tabs:** leave Jellyfin Enhanced tab links alone and keep the TV home native ([16fadca](https://github.com/JellyUX/Homepage/commit/16fadcac5deacfdddd6378af9a0643307d984227))

## [3.1.0](https://github.com/JellyUX/Homepage/compare/v3.0.0...v3.1.0) (2026-11-28)

### Features

* **admin:** manage an imported list from its section card ([5925ff8](https://github.com/JellyUX/Homepage/commit/5925ff85a0faafdee08160254e0d95722f2996b1))
* **configuration:** export and import everything the plugin keeps ([320d815](https://github.com/JellyUX/Homepage/commit/320d81529d64557b8cd9aa82809b03638b81e098))
* **configuration:** move the dates of the seasonal sections to their row ([a561ca8](https://github.com/JellyUX/Homepage/commit/a561ca8e744e76c87aa2f0f3efc4fc89f125224e))
* **lists:** import a list file and keep it intact on the server ([706f4df](https://github.com/JellyUX/Homepage/commit/706f4df082dfd897aa04ef776ab0404f8e5d4379))
* **lists:** match an imported list to the library and report the result ([a66f804](https://github.com/JellyUX/Homepage/commit/a66f80479e7a666acb91e4cdd6efc626b8860b32))
* **lists:** show an imported list as a section backed by a Jellyfin collection ([bcf7706](https://github.com/JellyUX/Homepage/commit/bcf7706508fff96c0c7e39767923b1344ac8c216))
* **sections:** show any section between a start date and an end date ([36dae5d](https://github.com/JellyUX/Homepage/commit/36dae5dffdf791e4311a088527babd330c92fb55))

## [3.0.0](https://github.com/JellyUX/Homepage/compare/v2.20.0...v3.0.0) (2026-11-28)

### ⚠ BREAKING CHANGES

* Jellyfin 10.11 is no longer supported. Servers on 10.11
stay on JellyUX Homepage 2.20.0, whose archive remains on its GitHub
release page.

### Features

* require Jellyfin 12.0 or newer ([35ca347](https://github.com/JellyUX/Homepage/commit/35ca347a576c1e2e26efffcfb044b2845701140a))

## [2.20.0](https://github.com/JellyUX/Homepage/compare/v2.19.0...v2.20.0) (2026-11-28)

### Features

* **web:** show a JellyUX tab at once from a first page read ahead ([1936793](https://github.com/JellyUX/Homepage/commit/19367933f37a8321271c7e5502cc15e4e2d6a9ff))
* **widgets:** read the home page ahead, with the rows the server already holds ([2be0e1f](https://github.com/JellyUX/Homepage/commit/2be0e1faaceadacf4367379a2ad57ec69e855fe8))

## [2.19.0](https://github.com/JellyUX/Homepage/compare/v2.18.3...v2.19.0) (2026-11-04)

### Features

* **configuration:** add the deferred sections freshness setting ([f9c0e8d](https://github.com/JellyUX/Homepage/commit/f9c0e8d25d05fd7aa6e7683405975efb02d37a2d))
* **widgets:** compute the stored home screens of active users every night ([7823e29](https://github.com/JellyUX/Homepage/commit/7823e29755f465a0cd3f738d0bbf356b1ace09d8))
* **widgets:** serve the deferred sections from a stored order with live user data ([de3b802](https://github.com/JellyUX/Homepage/commit/de3b80252904bd39904f80c2e9874b4c0211005c))

### Bug Fixes

* **configuration:** drop the help sentence the deferred freshness added to the session TTL ([c1cf991](https://github.com/JellyUX/Homepage/commit/c1cf9912c8d5a6e09dae4f35bad7bd1e7e65a717))
* **widgets:** forget the stored home screen on an access change and keep early marks ([5559917](https://github.com/JellyUX/Homepage/commit/55599170eb0c5f7e7b0638d28a4417310c9c224d))
* **widgets:** keep a margin in the daily random draw of a section ([28af8ed](https://github.com/JellyUX/Homepage/commit/28af8ed67fcf58f7dd4a4119d5652fed18ecb495))
* **widgets:** keep background computes apart from visits and bound what they cache ([64cb1b0](https://github.com/JellyUX/Homepage/commit/64cb1b099e81246ca9d72c333e36018f9f3f7ebb))
* **widgets:** keep the probed page of a deferred row that has no library ids ([44876f0](https://github.com/JellyUX/Homepage/commit/44876f0f4f0f34513a1bb29913c26e9aba54a951))
* **widgets:** pace the nightly home sections task so it never starves native requests ([1ed4fbb](https://github.com/JellyUX/Homepage/commit/1ed4fbb89c48c236c6ac9afbbc6f1eccc0c3646a))
* **widgets:** probe at most one row per processor on small servers ([0941dc9](https://github.com/JellyUX/Homepage/commit/0941dc933809216469ce2f4d630c0aa8eb5534f6))
* **widgets:** reach the stored home sections from every cache invalidation ([cdea100](https://github.com/JellyUX/Homepage/commit/cdea100a83b5e47f8b675527fb73195af458e6ac))
* **widgets:** read a failing stored row live and keep featured rows ranked ([2dfa929](https://github.com/JellyUX/Homepage/commit/2dfa9293ced828ed8515e968ef21d742ea8f2eef))
* **widgets:** read the stored home screens and computed pages without extra calls ([78d4ff6](https://github.com/JellyUX/Homepage/commit/78d4ff6ba8bf604e49756b1e193c3cfcc88e9a25))
* **widgets:** recompute a damaged stored home screen instead of serving it ([6bb5efe](https://github.com/JellyUX/Homepage/commit/6bb5efe94f3938469993e8d313ae2a0f497f60c6))
* **widgets:** recompute the active users' home screens after a library scan ([b2917ee](https://github.com/JellyUX/Homepage/commit/b2917eea0302077f4e6db8d695808298d3bf96f7))
* **widgets:** warm the home screens from their stored order after a start ([71a5443](https://github.com/JellyUX/Homepage/commit/71a5443fd71a19a79cb3d3bf93a364682f3a1268))

## [2.18.3](https://github.com/JellyUX/Homepage/compare/v2.18.2...v2.18.3) (2026-11-03)

### Bug Fixes

* **personalized:** serve the default home at once to a user who played nothing ([764fe5d](https://github.com/JellyUX/Homepage/commit/764fe5dd698080c6d6fad58dc0315b10ed329f0d))
* **widgets:** bound how long a library scan holds the section page changes ([58c3812](https://github.com/JellyUX/Homepage/commit/58c38129a24414a16239610c30d46ee79168cfc6))
* **widgets:** clear every library section when a folder or a library is removed ([5bba6bb](https://github.com/JellyUX/Homepage/commit/5bba6bb6bb34442fbe9f97d3c2bbe1e18af18a8d))
* **widgets:** clear the section pages once per library scan, not once per item ([453f6b0](https://github.com/JellyUX/Homepage/commit/453f6b06b475d39d0d3098af2195e8f8fce12964))
* **widgets:** drop only the section pages whose sources changed ([420a7f2](https://github.com/JellyUX/Homepage/commit/420a7f2d2ad4b453cdcbf413a80f2f7aec315f57))
* **widgets:** keep section pages through playback and refresh them after it ends ([43fbf53](https://github.com/JellyUX/Homepage/commit/43fbf5343178cfdac2bc341c8bcc5311668a8b5b))
* **widgets:** mark section pages stale only for the playback ends DR-032 names ([08b2703](https://github.com/JellyUX/Homepage/commit/08b270312ea57b87874716059a7e76c34c3ec090))
* **widgets:** mark the personalized pages stale again when a new scoring is stored ([8ca0193](https://github.com/JellyUX/Homepage/commit/8ca01939e35e8375f11cf83dc4fb7eaf22858549))
* **widgets:** read stale section pages again in a queue apart from the layout rebuilds ([83e2df4](https://github.com/JellyUX/Homepage/commit/83e2df4c176eeae68a0f5c866b0126929e9a2038))

## [2.18.2](https://github.com/JellyUX/Homepage/compare/v2.18.1...v2.18.2) (2026-11-03)

### Bug Fixes

* **featured:** fetch the active banner backdrop first on a phone ([3069288](https://github.com/JellyUX/Homepage/commit/3069288e505897ef98b1da87e72faf032d0e102e))
* **featured:** keep the banner thumbnails across rotations ([6ce9d13](https://github.com/JellyUX/Homepage/commit/6ce9d135d50b593b4ac34c18b05ae9e9a0abd5b2))
* **featured:** request banner backdrops at 2 device pixels at most on a phone ([d508c30](https://github.com/JellyUX/Homepage/commit/d508c303c8a484b1f825db30ae3c14a0e44b9040))
* **featured:** request the banner backdrop width once on high density screens ([fe9b77e](https://github.com/JellyUX/Homepage/commit/fe9b77e238e7db86490b071c9d365306082099bd))
* **home:** ask the card images of the JellyUX rows at quality 80 ([9a58d22](https://github.com/JellyUX/Homepage/commit/9a58d22169e985efe2ae418e3ebc89690cb9b14f))
* **home:** read the rows below the first screen when the page is idle ([0172e2e](https://github.com/JellyUX/Homepage/commit/0172e2ef6b965f99f0762b45d602ae6593b1da18))
* **inject:** keep a bounded number of bundles in memory ([d1fb510](https://github.com/JellyUX/Homepage/commit/d1fb510d6146419dc26ece78ff301d7d7ee5e653))
* **inject:** load the banner script only when a section is featured ([a21edba](https://github.com/JellyUX/Homepage/commit/a21edbac007ea75351ca11a3702357ca7c344b2a))
* **inject:** load the tab and detail page scripts after the home page ([32f078a](https://github.com/JellyUX/Homepage/commit/32f078ac39628d1b3a1a56d6eaf692e222014715))
* **inject:** name the files of a bundle URL instead of their positions ([3993e66](https://github.com/JellyUX/Homepage/commit/3993e66604adbf202890b466ba8726c4a51ac6a8))
* **inject:** run each file of a bundle in a function of its own ([c8fd818](https://github.com/JellyUX/Homepage/commit/c8fd8183c5afd4a505e10166a79ce9f1c8d83539))
* **tabs:** leave the address alone when the page left the home before its tab opened ([70838df](https://github.com/JellyUX/Homepage/commit/70838dfccd67df6434e6465bc68a34cb485ad354))
* **tabs:** render a JellyUX tab opened before its script started ([4b9d0b9](https://github.com/JellyUX/Homepage/commit/4b9d0b9057005cadbc9021b426c041b7a7f2d43a))
* **tabs:** show the Watchlist cards of a page loaded on its tab address ([93c01d0](https://github.com/JellyUX/Homepage/commit/93c01d07ae8ec8aa213e8e08327eb7990af2f27f))

## [2.18.1](https://github.com/JellyUX/Homepage/compare/v2.18.0...v2.18.1) (2026-11-02)

### Bug Fixes

* **api:** answer every authenticated route with Cache-Control private, no-cache ([9233549](https://github.com/JellyUX/Homepage/commit/92335490e221e7c48536eca6f3317bb4a3bc4b0d))
* **featured:** read a featured section with fewer than 3 backdrops as cards ([83f6f76](https://github.com/JellyUX/Homepage/commit/83f6f7697b12033334007f777a96b3a058019da0))
* **featured:** read only the banner's slides with the slide fields ([8d44cc9](https://github.com/JellyUX/Homepage/commit/8d44cc9d4341508876c3145e1597c8a6a4673971))
* **inject:** give the patched index.html to a browser that cached the native one ([7d3757c](https://github.com/JellyUX/Homepage/commit/7d3757cba6269faf98a7afe9f798973422233f0e))
* **inject:** remember the ETag the patched chunk starts with, not the native one ([85cf447](https://github.com/JellyUX/Homepage/commit/85cf447fb66f67dd6fb6e0bc6adcae3eb2baadb2))
* **inject:** stop revalidating a cached native chunk against the patched one ([a7e5fcc](https://github.com/JellyUX/Homepage/commit/a7e5fccd16890671c010fe8a11f4c29f8313ea16))
* **inject:** stream the chunks when looking for loadSections at startup ([5435001](https://github.com/JellyUX/Homepage/commit/5435001e97e36e1e223a4970e33bb038bc09cc29))
* **library:** check the watch history with a lean read and load only the page ([e619a28](https://github.com/JellyUX/Homepage/commit/e619a28636ae5c98776a4469e2fd7f020b93debb))
* **watchlist:** answer an empty watchlist without reading the library ([eb7df94](https://github.com/JellyUX/Homepage/commit/eb7df94a391c94ef6ece9bc4c52a6371344dd0fb))

## [2.18.0](https://github.com/JellyUX/Homepage/compare/v2.17.5...v2.18.0) (2026-11-02)

### Features

* **tabs:** merge Progress and History into one History tab with Movies and Series sub-tabs ([9b2e335](https://github.com/JellyUX/Homepage/commit/9b2e335802799aeb8e22ebb49a7bed8134329675))
* **tabs:** send an old link to the Statistics tab to its new position ([ca77f27](https://github.com/JellyUX/Homepage/commit/ca77f27e198ddf922517181519f409dffd922a4c))
* **tabs:** show the JellyUX tabs in the header of the Jellyfin 12 Modern layout ([3546a78](https://github.com/JellyUX/Homepage/commit/3546a7862b2f9941acd302b7685f915adeba8fca)), closes [#favoritesTab](https://github.com/JellyUX/Homepage/issues/favoritesTab)

### Bug Fixes

* **admin:** drop the home kept in memory when the admin page saves the configuration ([a634f6d](https://github.com/JellyUX/Homepage/commit/a634f6df4174143b720b631cd395ead76c13dd33))
* **breadcrumb:** show the trail under the top bar of the Jellyfin 12 Modern layout ([a3caef3](https://github.com/JellyUX/Homepage/commit/a3caef36fbdd0d8b2ff96d97f38781b57036e47c))
* **history:** name the History tab in the address when a sub-tab opens ([da09fc2](https://github.com/JellyUX/Homepage/commit/da09fc21dab9a49b4b22f570ae855e98b2136a9f))
* **home:** check the age of a kept row when it is read, not only when the home mounts ([de3289a](https://github.com/JellyUX/Homepage/commit/de3289a16a2e3a34117c52cd6a04bab64fb921bd))
* **home:** count only a server-spliced pane as proof of the home-html patch ([0f7d441](https://github.com/JellyUX/Homepage/commit/0f7d4414609e18ed71f5653e728d4ba7d261a705)), closes [#jux-tab-watchlist](https://github.com/JellyUX/Homepage/issues/jux-tab-watchlist)
* **home:** paint the home kept in memory on the way back to the Jellyfin 12 Modern home ([3074ce2](https://github.com/JellyUX/Homepage/commit/3074ce23d954efed4b0bc534013a5a36f29dd533))
* **tabs:** open the tab an address names on the Jellyfin 10.11 home, in the view on screen ([14cd447](https://github.com/JellyUX/Homepage/commit/14cd4473621d8cd3e06f47e8a25ce3bbcec2a2ad))
* **tabs:** reach History and the Watchlist from other pages in every layout and width ([ccdc77b](https://github.com/JellyUX/Homepage/commit/ccdc77b23550ad67eac93d1bf4e5c64f864f41da))
* **tabs:** send an old Statistics link to tab 4 when it is followed inside the Modern home ([6f597e5](https://github.com/JellyUX/Homepage/commit/6f597e5aa67b166cc051b9d1d71747c7e9754b46))
* **tabs:** take the Modern entries and panes back when a user turns JellyUX off ([70a5338](https://github.com/JellyUX/Homepage/commit/70a533825a5bc88c8e8c2d4770e592d50dd1fb1f))

## [2.17.5](https://github.com/JellyUX/Homepage/compare/v2.17.4...v2.17.5) (2026-11-01)

### Bug Fixes

* **admin:** warn of the deletion of a disabled plugin only on Jellyfin 10.11 ([2b8b5ae](https://github.com/JellyUX/Homepage/commit/2b8b5ae90223267bbc08b71533662f7d27b71058)), closes [jellyfin/jellyfin#17521](https://github.com/jellyfin/jellyfin/issues/17521)
* **collections:** leave Included In to the native collections section of Jellyfin 12 ([956ad76](https://github.com/JellyUX/Homepage/commit/956ad767e8cedda8189def3c337725a96ce335d2)), closes [#collectionsCollapsible](https://github.com/JellyUX/Homepage/issues/collectionsCollapsible)
* **collections:** place Included In in the secondary container when detailPageContent is gone ([d1a2151](https://github.com/JellyUX/Homepage/commit/d1a215152f3b8f0b9816eb211d265b36a1789355))
* **home:** expect the JellyUX tab panes only on a page that loaded the home-html chunk ([c46d66d](https://github.com/JellyUX/Homepage/commit/c46d66d2c5424dcc262bc75d7605cc2512ab9214))
* **home:** see the home-html chunk even when the resource timing buffer is full ([b6757a4](https://github.com/JellyUX/Homepage/commit/b6757a4876d9226d7307a310ecc62f06fb7235d8))
* **inject:** read cardBuilder through the access the Jellyfin 12 home chunk uses ([69da0b1](https://github.com/JellyUX/Homepage/commit/69da0b1e73b7d218b2949448d24fd71323043a80))
* **inject:** splice the cardBuilder access only when the module proves it ([77cad9a](https://github.com/JellyUX/Homepage/commit/77cad9aaf5df2b37d15c712faf9408fb2aebd47e))

## [2.17.4](https://github.com/JellyUX/Homepage/compare/v2.17.3...v2.17.4) (2026-10-31)

### Bug Fixes

* **collections:** read collection members on Jellyfin 12.3 and later ([490bc8e](https://github.com/JellyUX/Homepage/commit/490bc8e3f8a21f28b90a38208e7fe5becb0be4de))
* **tmdb:** keep a video with an empty version link as the primary on Jellyfin 12 ([8461219](https://github.com/JellyUX/Homepage/commit/84612195e07133185ddeab14d8e67937fd9fc831))
* **tmdb:** tell alternate versions apart on Jellyfin 12 ([e4e0c56](https://github.com/JellyUX/Homepage/commit/e4e0c56c9361da4e9e2f047bc23ad1ef03d6b7c2)), closes [#if](https://github.com/JellyUX/Homepage/issues/if)
* **widgets:** report a mismatched build from the layout probe and through wrapped exceptions ([5701efb](https://github.com/JellyUX/Homepage/commit/5701efbf1191917369f1aa55a5ad65aa6d601085))
* **widgets:** tell the administrator when a section fails on a mismatched Jellyfin ([52d1f72](https://github.com/JellyUX/Homepage/commit/52d1f725d85a62c11708ed634004e464d8af15b4))

## [2.17.3](https://github.com/JellyUX/Homepage/compare/v2.17.2...v2.17.3) (2026-10-31)

### Bug Fixes

* **admin:** fill and save the admin page view on screen ([78ff2c8](https://github.com/JellyUX/Homepage/commit/78ff2c83007fef6d60db2ff9bd66057bfe813d03))
* **admin:** tie the labels and tabs of a second admin view to its own fields ([55258a4](https://github.com/JellyUX/Homepage/commit/55258a43f623e902a4e2f4528a6b711d98f3e6d9))

## [2.17.2](https://github.com/JellyUX/Homepage/compare/v2.17.1...v2.17.2) (2026-10-31)

### Bug Fixes

* **admin:** bring a refused field into view instead of a silent Save ([c98450a](https://github.com/JellyUX/Homepage/commit/c98450a0cae73203828a095d1f8810e97f0563d1))
* **breadcrumb:** drop a trail whose answer comes after leaving the page ([0ad40e5](https://github.com/JellyUX/Homepage/commit/0ad40e50356a95146f67a05bc6e7a5fdc5c133ae))
* **breadcrumb:** drop the header's paint containment only while a trail shows ([fd71948](https://github.com/JellyUX/Homepage/commit/fd719488ab9fbefbf7dd2ece854069d315f8c1d3))
* **home:** forget a banner swipe the browser cancelled ([a0fc739](https://github.com/JellyUX/Homepage/commit/a0fc739aa81cf49627c9554437f3971ae7f67117))
* **home:** give up on a silent server in the home rows and item lookups ([b80b9f3](https://github.com/JellyUX/Homepage/commit/b80b9f337fa950bf87af564922421d35529a9c96))
* **home:** hold a featured banner's phone height while it waits ([cf30aa7](https://github.com/JellyUX/Homepage/commit/cf30aa79d33434ff6b0d59adb0f660af058d2f2d))
* **home:** keep a paused banner paused when its section refreshes ([4223203](https://github.com/JellyUX/Homepage/commit/4223203d73f11d01eb5a3e44c89e749ed6ed61da))
* **home:** keep the banner on its slide when its section refreshes ([7e3f61d](https://github.com/JellyUX/Homepage/commit/7e3f61def42d4f071b45564ab5bc37a6f9d78e03))
* **home:** scroll a featured section's fallback cards in a native scroller ([d7c252f](https://github.com/JellyUX/Homepage/commit/d7c252f4b5bc16e9cdb8be50b452459567322465))
* **home:** show a featured slide's title when its logo fails to load ([192bbcf](https://github.com/JellyUX/Homepage/commit/192bbcf790861cc8f985e2cda6d10352e712e979))
* **tabs:** give up on a silent server in the tabs, collections and library requests ([47be0f4](https://github.com/JellyUX/Homepage/commit/47be0f4d13f77bf3a626bf6854cd6b9ec16b5f5a))
* **user-settings:** follow the JellyUX switch read from the server ([705aec5](https://github.com/JellyUX/Homepage/commit/705aec52be5a31fa9ce2379dcecfea308e1d4efc))
* **user-settings:** leave the JellyUX switch alone on an empty settings answer ([98a9006](https://github.com/JellyUX/Homepage/commit/98a9006f4899a4675ad108ff69e204b721cc1fce))
* **user-settings:** tell a server error from a lost connection on save ([38a41e4](https://github.com/JellyUX/Homepage/commit/38a41e4882e7bf8717266aa95f91192b68d7c7f4))

## [2.17.1](https://github.com/JellyUX/Homepage/compare/v2.17.0...v2.17.1) (2026-10-24)

### Bug Fixes

* hide the chunk guard message away from the home page ([f2368cf](https://github.com/JellyUX/Homepage/commit/f2368cf29074061f7f2387ef937ab17f452c5747)), closes [#jux-chunk-notice](https://github.com/JellyUX/Homepage/issues/jux-chunk-notice)
* keep a Min votes of 0 on the admin page ([71588d3](https://github.com/JellyUX/Homepage/commit/71588d327b36f930e645122be40f6425937a6acb))
* move the detail breadcrumb under the header on narrow screens ([6c6083a](https://github.com/JellyUX/Homepage/commit/6c6083a3865e9a0884e83322bd0934d23b701fdf))
* paint the narrow-screen breadcrumb past the header's containment ([748262a](https://github.com/JellyUX/Homepage/commit/748262a812a70cc9beff89097ae11ad261fa630a))

## [2.17.0](https://github.com/JellyUX/Homepage/compare/v2.16.0...v2.17.0) (2026-10-23)

### Features

* carry a featured flag and a minimum rating on each row ([bf5dc22](https://github.com/JellyUX/Homepage/commit/bf5dc22f2e9ae461b4752b9313b02e58a9b311aa))
* let the admin feature a section and set its minimum rating ([baa4f0c](https://github.com/JellyUX/Homepage/commit/baa4f0c696144f05d1895619dbfb06983c883902))
* serve featured sections with overview, logo and backdrop ([547e006](https://github.com/JellyUX/Homepage/commit/547e006f17535f9e69bf4529bb103532fd9a8315))
* show a featured section as a banner on the home page ([31fb23c](https://github.com/JellyUX/Homepage/commit/31fb23c59eb9151130ef0832f2ac925863933a8c)), closes [#00a4dc](https://github.com/JellyUX/Homepage/issues/00a4dc)

### Bug Fixes

* keep the featured banner readable on a light theme ([d119d74](https://github.com/JellyUX/Homepage/commit/d119d743445cb9d7d29ef40cf4084073a9f1e430))
* keep the titles without a backdrop of a featured section for its cards ([ab4769c](https://github.com/JellyUX/Homepage/commit/ab4769ce8c02ca1859d4ed80172594481001da88))
* normalize an unknown row view mode on load and save ([ccb66ef](https://github.com/JellyUX/Homepage/commit/ccb66ef2a09a447d7633212a4c8b7ce2db0e2741))
* release a left banner, keep its focus and load a deferred logo ([79d5f95](https://github.com/JellyUX/Homepage/commit/79d5f95ca14499938ccbf77472c10bc2d4433053))

## [2.16.0](https://github.com/JellyUX/Homepage/compare/v2.15.3...v2.16.0) (2026-10-23)

### Features

* split the admin page into three tabs that track unsaved changes ([408ed2b](https://github.com/JellyUX/Homepage/commit/408ed2bffdc570e32f35eb6a870918a43d9506f9))

### Bug Fixes

* answer the admin's TMDb and Wikidata lookups within 8 seconds ([4dbdc94](https://github.com/JellyUX/Homepage/commit/4dbdc94a5eb153dd2dec2fb7f50457cca1faeae7))
* end a Refresh now at once when no TMDb key is saved ([bc30ee9](https://github.com/JellyUX/Homepage/commit/bc30ee9a7578b9061f820c06176c0d8862751042))
* follow a Refresh now from the statuses before it, and keep its outcome ([11905ba](https://github.com/JellyUX/Homepage/commit/11905bac9b0d1bad3b7f9726b8bf4419aed079a6))
* follow a Refresh now until every TMDb list is done ([4006973](https://github.com/JellyUX/Homepage/commit/4006973a358b29950d6f81a4ea06b342a36884e1))
* keep every unsaved admin change across a return, a reload or a Save ([2aabc0d](https://github.com/JellyUX/Homepage/commit/2aabc0d792e2584364023430028426876b686e78))
* let a cancelled caller stop TMDb and Wikidata requests ([c847c31](https://github.com/JellyUX/Homepage/commit/c847c3133b218861893e32cfe884ca3fca53faeb))
* name the admin tabs with unsaved changes to screen readers ([95aef38](https://github.com/JellyUX/Homepage/commit/95aef387642f809c8d4956f4d9a610533d2bcfc2))
* show the admin page without waiting for the TMDb countries and genres ([60ad9c9](https://github.com/JellyUX/Homepage/commit/60ad9c9823fe7dc0e540216ea45c48df4cd5c67f))
* tell the admin why a TMDb list stayed empty ([cefcb2d](https://github.com/JellyUX/Homepage/commit/cefcb2d329f2c0347407fb1540848ee4903e6825))

## [2.15.3](https://github.com/JellyUX/Homepage/compare/v2.15.2...v2.15.3) (2026-10-23)

### Bug Fixes

* build the client labels and the jux-i18n.js script once ([550d063](https://github.com/JellyUX/Homepage/commit/550d06357679afeab03c5a28ff4b058760a5af08))
* fetch a home row only when it comes within one screen of the viewport ([9784a4f](https://github.com/JellyUX/Homepage/commit/9784a4f8673a013433f86a44e77b847bbf282e08))
* keep a long home section title clear of the scroll buttons ([3dfb8c2](https://github.com/JellyUX/Homepage/commit/3dfb8c23864a19c5d9fee158037143db7e4b508c))
* keep the grey cards of a waiting home row still ([5d3eed2](https://github.com/JellyUX/Homepage/commit/5d3eed2738147178370839e5aeec21b30fe59077))
* read the statistics once for the History tiles and the Statistics tab ([fa6c23a](https://github.com/JellyUX/Homepage/commit/fa6c23aca508afb2777e4fd548e6ccebf9354201))
* stop sending the section order no client reads ([ee170ec](https://github.com/JellyUX/Homepage/commit/ee170ec46f0851500a9b3c9408438f882d3a47d6))

## [2.15.2](https://github.com/JellyUX/Homepage/compare/v2.15.1...v2.15.2) (2026-10-22)

### Bug Fixes

* build no DTO in the home layout probe ([733a260](https://github.com/JellyUX/Homepage/commit/733a2604da81b372a9fef21d8707fd94b7fc0aee))
* build recently active users' home screens ahead after a restart ([80121a4](https://github.com/JellyUX/Homepage/commit/80121a4d5298f3b1287c67f84b19cc9039c393fc))
* check a tab's per-user file once per read ([3c68e4d](https://github.com/JellyUX/Homepage/commit/3c68e4def65f753e62ca050c4379c04cc1fb8648))
* clear the rating when an item is removed from the watchlist instead of disliking it ([3ddd4d8](https://github.com/JellyUX/Homepage/commit/3ddd4d8d124ff7349e8f1dc967c7c8da880df634))
* drop a user's cached home screen after an administrator changes what they may see ([07c0c8f](https://github.com/JellyUX/Homepage/commit/07c0c8fbe653b161009d970b5697784e27dd904d))
* drop cached home section pages when a TMDb or Rewards list is rewritten ([ecb2547](https://github.com/JellyUX/Homepage/commit/ecb25474d0f92a9cf8acbb508c1d706da316771f))
* keep building the other users' home screens ahead after one is cancelled ([f7e5597](https://github.com/JellyUX/Homepage/commit/f7e5597d807881e8b041e61852cbb89c80c06ca4))
* keep each user's liked ids in memory for the watchlist buttons ([5625463](https://github.com/JellyUX/Homepage/commit/56254631d85e7a7fe4176c8f4279a376ecc587d1))
* never overwrite a user's settings file that could not be read ([3a53468](https://github.com/JellyUX/Homepage/commit/3a53468e9c920ab65d88a87eacd4d9367b8fadfb))
* read each user's settings file once instead of on every request ([ee98782](https://github.com/JellyUX/Homepage/commit/ee98782fea2f0a507891afd2353297b444352571))
* read the movie library once per Rewards refresh instead of once per row ([ac72cde](https://github.com/JellyUX/Homepage/commit/ac72cde141bba6264bdb7b47f8f47cdf087a4698))
* read the request's user from Jellyfin's claims instead of a second token lookup ([bdb15bb](https://github.com/JellyUX/Homepage/commit/bdb15bb0161065dacf57d9d338efb34bf698d690))
* recompute a user's favorite genres and people after their access changes ([e5404ca](https://github.com/JellyUX/Homepage/commit/e5404cafcffcbdb683a4c15beff6938904ff4d72))
* remember the home language only from the user's own home screen ([b50b919](https://github.com/JellyUX/Homepage/commit/b50b9192022838fd3b21780b510cf7e444bed6d5))
* remember the language of each user's last home screen ([ca1ad4d](https://github.com/JellyUX/Homepage/commit/ca1ad4de164b984381d1e00a1f89eeaa58f8dc75))
* serve home sections from the layout probe and keep them per user ([6176de1](https://github.com/JellyUX/Homepage/commit/6176de143b97ccfc739d784d8064f2045d46b33c))
* write only the fields read back to the TMDb and Rewards caches ([7be0859](https://github.com/JellyUX/Homepage/commit/7be0859aa8413518657fb23af655a9182aec82b3))

## [2.15.1](https://github.com/JellyUX/Homepage/compare/v2.15.0...v2.15.1) (2026-10-20)

### Bug Fixes

* keep only ids in the TMDb library index instead of whole library items ([e179629](https://github.com/JellyUX/Homepage/commit/e179629136fa5cb0bcc4ef0330ad15b4a053c7f0))
* let one failed library read fail only its own TMDb list ([2c90208](https://github.com/JellyUX/Homepage/commit/2c90208a4e58b357b9434dfc91fb04e3a0cd1c92))
* log a skipped TMDb task run instead of completed when a refresh is running ([5e1cb5b](https://github.com/JellyUX/Homepage/commit/5e1cb5b6d9c5db2d70b0354ad465f6a2a0c255c8))
* match TMDb and Rewards titles against one in-memory library index ([b56626f](https://github.com/JellyUX/Homepage/commit/b56626fb37adb45c42c7c48179857cb855d4ab41))
* probe the layout rows four at a time instead of one after another ([8474454](https://github.com/JellyUX/Homepage/commit/84744547f1468ae5f6499d611c7354616f3c8296))
* refresh each TMDb list on TMDbRefreshIntervalHours, checked hourly ([1d6231e](https://github.com/JellyUX/Homepage/commit/1d6231e7412680155dd30aa2a8223f027b978f9a))
* serve the expired layout while one background rebuild replaces it ([22f05c4](https://github.com/JellyUX/Homepage/commit/22f05c43028c037603848a3bc67e80d195c9134e))
* skip the hourly TMDb refresh without an API key and empty lists' library reads ([69cd26a](https://github.com/JellyUX/Homepage/commit/69cd26ac883a0594e27f408513d9e6f0263de83b))
* start a new layout build after a cache clear instead of joining the old one ([f7a2fe8](https://github.com/JellyUX/Homepage/commit/f7a2fe89f92734ac3f15a9cb7af5c51bf8d87b52))
* stop asking TMDb every refresh for titles that have no IMDb id ([8d761ec](https://github.com/JellyUX/Homepage/commit/8d761ec5acbca5ea86833d48ec6e93c8fe5f2e9b))

## [2.15.0](https://github.com/JellyUX/Homepage/compare/v2.14.2...v2.15.0) (2026-10-19)

### Features

* offer to restore the last saved configuration when Jellyfin blanked it ([a48cf68](https://github.com/JellyUX/Homepage/commit/a48cf6809104a5f74c1a84405064b622b299b2fd))

### Bug Fixes

* check a Rewards Q-id the way the server does, and say when a Save is refused ([972762b](https://github.com/JellyUX/Homepage/commit/972762b452b8006917b9db38d48282d787ae0693))
* create the data directory again on each write after a failed start ([41659b0](https://github.com/JellyUX/Homepage/commit/41659b063f2c5aa2b317e992582153d0717b16a0))
* fall back to the File Transformation assembly version when the plugin manager does not list it ([48382f1](https://github.com/JellyUX/Homepage/commit/48382f1aab4fe0c70d30abd75bba4e0238c897a9))
* keep a just watched title when a background refresh of History or Progress ends after it ([e235b67](https://github.com/JellyUX/Homepage/commit/e235b67403530521e1a16099120a744a91ff9283))
* keep each admin row its own id when two search results share a name ([3ebdd9c](https://github.com/JellyUX/Homepage/commit/3ebdd9c5de2b117ed9dd09b7a1943a9b512d49ec))
* keep the plugin services up when the data directory cannot be created ([a48a680](https://github.com/JellyUX/Homepage/commit/a48a680eff85adc03c57bf297229fc941b49b915))
* keep the Rewards and Discover ids when the admin page is saved unchanged ([571fb07](https://github.com/JellyUX/Homepage/commit/571fb073b7fb0c6cf05b5e604b7b66d72bfdfa54))
* refuse to save a Rewards section that has no ceremony or category ([466f65a](https://github.com/JellyUX/Homepage/commit/466f65a3e29dda3159fd7a7e0e24d98fcd860913))
* reload the home page for a stale chunk only when the server patched it ([68421c0](https://github.com/JellyUX/Homepage/commit/68421c02a6109221eb859d6379e60887c16ca56d))
* report a refused disk write instead of answering as if it was saved ([6439928](https://github.com/JellyUX/Homepage/commit/64399286f844f4fa21c5b297cb2652c991194a19))
* serve the collections index from memory when the disk refuses it ([f21961b](https://github.com/JellyUX/Homepage/commit/f21961b677da83c23eef0f8e0dcccebdfc41e24e))
* show no Jellyfin Web drift message when the server could not check the chunk ([0018586](https://github.com/JellyUX/Homepage/commit/001858681d672c5678e78ecc0c1871315ed56592))
* show the admin and user settings errors in the error color, not as grey help text ([a338729](https://github.com/JellyUX/Homepage/commit/a33872999f611dd1e8c15c34467bcd5a9f441fb6))
* tell the admin and the client when the home page could not be patched ([ed21e49](https://github.com/JellyUX/Homepage/commit/ed21e49e7b589e2638bd77de40a37f2986c3fd4a))
* warn about a disabled plugin before the restart, while Jellyfin reports it as Restart ([5ba49ef](https://github.com/JellyUX/Homepage/commit/5ba49ef3f014e946f1b6caf6e3ce033d4f50aa38))
* warn the admin that a disabled JellyUX or File Transformation can be deleted at restart ([23c14fb](https://github.com/JellyUX/Homepage/commit/23c14fbb71bbfcb34ce45e067ed55667b33c5bb8))
* warn the admin when File Transformation is older than 3.0 ([a5fd4a5](https://github.com/JellyUX/Homepage/commit/a5fd4a5e870dc89e0aa201095ac825b1dda7d959))
* write the configuration copy through one logged instance, and test its wiring ([77907ce](https://github.com/JellyUX/Homepage/commit/77907cee9ef92f1d7cbc4a270e4c2e76a45a9614))

## [2.14.2](https://github.com/JellyUX/Homepage/compare/v2.14.1...v2.14.2) (2026-10-18)

### Bug Fixes

* drop a home section answer that arrives after the user left home ([d372130](https://github.com/JellyUX/Homepage/commit/d3721306335472adfd685a54c3c8a5f740eec373))
* fall back to the native home screen when Sections never answers ([d179975](https://github.com/JellyUX/Homepage/commit/d1799755aebe0ab7b10afe826c1204b93666c0c7))
* give the TV layout the native home screen back ([f6e4c28](https://github.com/JellyUX/Homepage/commit/f6e4c28e3f7f079599fcab6641edf0db9b84eca9))
* hand an empty home screen to Jellyfin and keep the error state safe ([6b6718c](https://github.com/JellyUX/Homepage/commit/6b6718c32c5736ebdf2087430b20ee77e9a905da))
* keep the detail-page modules off for a user who turned JellyUX off ([da9f04b](https://github.com/JellyUX/Homepage/commit/da9f04b2f3a21a13f96884a1c1a89dc244f7a6b1))
* keep working when the browser storage is blocked or full ([1afab8f](https://github.com/JellyUX/Homepage/commit/1afab8facd022156732cb29a328b205925e1bc8d))
* read the user state once per tab when the server cannot answer ([b632cac](https://github.com/JellyUX/Homepage/commit/b632cacc9a3833a12c50bbbeac875c5ef896d38b))
* retry a failed deferred home page and isolate a failing section ([db3fea5](https://github.com/JellyUX/Homepage/commit/db3fea5bd1204832220c1d18d3ee64b6884389cc))
* show the breadcrumb again on a detail page reopened from home ([75ebbd1](https://github.com/JellyUX/Homepage/commit/75ebbd1c4a124a350ec350809995d90132a6e6e2))
* stop the client polls that ran with no bound or on the wrong page ([a29567c](https://github.com/JellyUX/Homepage/commit/a29567cb2b17ecb690b9763062cfba71d3ed9b60))
* stop the library infinite scroll from re-arming at the end of the list ([ddedf55](https://github.com/JellyUX/Homepage/commit/ddedf55261559be89a88bd92695fac1140f02fb0))

## [2.14.1](https://github.com/JellyUX/Homepage/compare/v2.14.0...v2.14.1) (2026-10-18)

### Bug Fixes

* let cold callers join a scoring computation without taking a queue place ([3dd61b5](https://github.com/JellyUX/Homepage/commit/3dd61b5b9e8b1664d0f978b583da24d0ab27c305))

## [2.14.0](https://github.com/JellyUX/Homepage/compare/v2.13.0...v2.14.0) (2026-10-13)

### Features

* add Recently Released and Top Rated in Library sections that need no TMDb ([15b0108](https://github.com/JellyUX/Homepage/commit/15b0108c67d7e5b151aa8dab6419bd2d192f15ca))
* filter a seasonal section by several genres or tags, and hide it without any ([05a9b33](https://github.com/JellyUX/Homepage/commit/05a9b330ca248d906bfab5452c8a8a0d0a2c8fad))
* read every client label from the language files, so a new language is one file ([cc01ad8](https://github.com/JellyUX/Homepage/commit/cc01ad8d25a475aa1f1812dcc3c0a328b02ce8bc))
* ship seasonal presets filtered by tag or genre, several per season ([7a69a30](https://github.com/JellyUX/Homepage/commit/7a69a304dd46221f9d32596e5ddb3b30a0ebf9c9))
* show how many cached TMDb items are in the library on the admin page ([5f09d49](https://github.com/JellyUX/Homepage/commit/5f09d494b08c635f51f49a71d30f3922c6f170d5))
* show the seasonal preset names in the user's language ([23f9e51](https://github.com/JellyUX/Homepage/commit/23f9e518d7298664947148ceaa453384a1dd36c5))

### Bug Fixes

* open a native list from the see all of every section that has one ([3626a57](https://github.com/JellyUX/Homepage/commit/3626a57f509e96b0b6798c42820bf2c8b61caff4))
* read the settings of the right row for each Personalized section ([fcd6c13](https://github.com/JellyUX/Homepage/commit/fcd6c13c01c5cd199816641e36dda2571826a2c7)), closes [type#rank](https://github.com/JellyUX/type/issues/rank)
* show at most two episodes of a series in Recently Added Episodes ([ed756ee](https://github.com/JellyUX/Homepage/commit/ed756ee772f32172ffe70979813c8084633f1d94))
* start a new Collection section at four cards like the other library sections ([e99e29e](https://github.com/JellyUX/Homepage/commit/e99e29e6aa5c6c5d1d50d19b9d787dab6605e7d0))

## [2.13.0](https://github.com/JellyUX/Homepage/compare/v2.12.1...v2.13.0) (2026-10-13)

### Features

* add a JellyUX block to the native Home preferences page ([0708718](https://github.com/JellyUX/Homepage/commit/070871851e80d8107b4e377e1e8887b157ae6b13))
* add the most watched series to the Statistics tab ([e6249a6](https://github.com/JellyUX/Homepage/commit/e6249a6f1b234bba14633adca534ab7b4e0e3fc7))
* hand every page back to Jellyfin for a user who turned JellyUX off ([e77ca74](https://github.com/JellyUX/Homepage/commit/e77ca74f31d0c41102b64ee9b090f4f92e38d7ef))
* let users hide home sections and turn JellyUX off for themselves ([6f9eb9e](https://github.com/JellyUX/Homepage/commit/6f9eb9eab07295bc2c1363377ec11d18177be8a3))
* list the unwatched episodes of a series from the Progress tab ([9e146a0](https://github.com/JellyUX/Homepage/commit/9e146a01eac66a278a0526cf5aaba782bd301489))
* load the Watchlist, Progress and History tabs 50 rows at a time ([1942c0f](https://github.com/JellyUX/Homepage/commit/1942c0f30e3c8a7528d52d2654be74ecf353da7b))
* remove a series from the watchlist after its last episode, behind a switch ([a06668f](https://github.com/JellyUX/Homepage/commit/a06668fe072fd843f5aeeaab1563ee526c65c50e))
* search the Watchlist, Progress and History tabs by name ([c717d22](https://github.com/JellyUX/Homepage/commit/c717d221a12a1e729ba6b8af2a120e41be4f2d90))
* show the watch date and two summary tiles in the History tab ([de5d0f0](https://github.com/JellyUX/Homepage/commit/de5d0f03228b138d624aaa25a95dc545541c4534))
* sort library sections by name, date, rating or a daily random order ([8949854](https://github.com/JellyUX/Homepage/commit/89498544969021f4e304a0b5d1cb0791688cc326))

### Bug Fixes

* drop finished series from the Progress tab ([63ad7e1](https://github.com/JellyUX/Homepage/commit/63ad7e12b1d8d8f1609422b45f6f8fcabd32724c))
* honor the native latest media preferences in the Recently Added sections ([2d1b01c](https://github.com/JellyUX/Homepage/commit/2d1b01cf9783caf9d0b4a2168c81c4381690302c))
* update the Progress, History and Statistics tabs after each watch ([ec14917](https://github.com/JellyUX/Homepage/commit/ec149177f82a6d8c97ce75014cbea5022c17da29))

## [2.12.1](https://github.com/JellyUX/Homepage/compare/v2.12.0...v2.12.1) (2026-10-13)

### Bug Fixes

* add the JellyUX tabs in the same frame as the native tabs ([b1fe806](https://github.com/JellyUX/Homepage/commit/b1fe8067e56fb174affa2243fe71e499e88931ff))
* align the tab titles, controls and tiles on the native page gutters ([8a766e2](https://github.com/JellyUX/Homepage/commit/8a766e220df4313b1dab55e33bd1d32fc282a92b))
* keep the JellyUX outlines visible in the light theme ([703345a](https://github.com/JellyUX/Homepage/commit/703345adcd967eed57f2ccc9ee95a3abb4d220e5))
* remove the snow overlay from the Christmas seasonal section ([437a8f0](https://github.com/JellyUX/Homepage/commit/437a8f01ad16e3c74c0879c4487fc6f38d42ba9a))
* shorten the Statistics tab on narrow screens and lay the stat tiles on a grid ([0406696](https://github.com/JellyUX/Homepage/commit/04066965575435b4f73f5e4eaf6213dd0c516f94))
* show a visible keyboard focus ring and name the progress bars ([fbbb0a9](https://github.com/JellyUX/Homepage/commit/fbbb0a98a73566ffa3adf0c9c78ccb7e566b0368))
* show one radio per option in the sort and filter dialogs ([852b9c5](https://github.com/JellyUX/Homepage/commit/852b9c50824f08ece9a4c978479c80879862138c))
* style Mark as watched as a pill aligned across the Series Progress row ([f548a0b](https://github.com/JellyUX/Homepage/commit/f548a0b524501f4d4f9d43ea267bc6b67510a2db))
* toggle a History favorite back and forth without reloading the tab ([6d59fb3](https://github.com/JellyUX/Homepage/commit/6d59fb392e27073c7e0d987b295f5a4007383aa6))

## [2.12.0](https://github.com/JellyUX/Homepage/compare/v2.11.1...v2.12.0) (2026-10-12)

### Features

* add a Preview button to every admin section card ([9742330](https://github.com/JellyUX/Homepage/commit/9742330ff95580aa48e3ed043f4c467166c76d8a))
* list the configuration page in the dashboard plugin menu ([b8597c3](https://github.com/JellyUX/Homepage/commit/b8597c3c90b1765c926661d1712878b7bf6c4c3a))
* move an admin section to any position by number or drag and drop ([9374141](https://github.com/JellyUX/Homepage/commit/93741413a8301bf6762e70786813156e20fbc4e2))
* preview an unsaved home section from the admin page ([c63bc9e](https://github.com/JellyUX/Homepage/commit/c63bc9e1c6b9185e763733d95c778713223f6567))

### Bug Fixes

* align the admin card controls and describe every way to reorder ([10b1e58](https://github.com/JellyUX/Homepage/commit/10b1e583b653f144ac6bd7a749e0b91e00a58f60))
* apply a typed section position on Enter instead of saving the page ([f5d079e](https://github.com/JellyUX/Homepage/commit/f5d079edcd611c81528660853f582720898c3400))
* classify the seasonal widget as Admin and choose admin editors by widget type ([a49514c](https://github.com/JellyUX/Homepage/commit/a49514cdbf944d17dcdd005d2ca5965bd590eb31))
* keep Save in view and fold the admin section cards into a summary line ([8b18957](https://github.com/JellyUX/Homepage/commit/8b18957fd1544fe51e9dc848a312961587400b60))
* mask the TMDb API key on the configuration page ([cc4c550](https://github.com/JellyUX/Homepage/commit/cc4c550495b7177ae9c0f0812dd9a3136f8b230c))
* move a section only once when its typed position is applied ([9f82eff](https://github.com/JellyUX/Homepage/commit/9f82eff3bce7b0ef88932e889a288f06f13e5ec9))
* serve the configuration page stylesheet without a one-hour cache ([fa2ec6e](https://github.com/JellyUX/Homepage/commit/fa2ec6ef683639de533a61c5089b7a5adefecf29))
* show the Now Playing region in full and keep the TMDb rows inside narrow screens ([65ff3c9](https://github.com/JellyUX/Homepage/commit/65ff3c99fea56feaee4ad4b4c2e670f408f28965))

## [2.11.1](https://github.com/JellyUX/Homepage/compare/v2.11.0...v2.11.1) (2026-10-12)

### Bug Fixes

* bound the paging and language parameters and honor MaxItems ([e65aa9e](https://github.com/JellyUX/Homepage/commit/e65aa9eef1c5af4e9d3527c89e9830909616f3a9))
* escape apostrophes and load card images through one shared core ([24c1ab3](https://github.com/JellyUX/Homepage/commit/24c1ab3a845aee53479a6f9e33ab0b4770970662))
* keep JellyUX failures out of the Jellyfin operations and tab answers ([8bebc60](https://github.com/JellyUX/Homepage/commit/8bebc602ca278677b9a5a193c3751593801eeba4))
* load the watchlist ids of each signed-in user, even after a slow sign-in ([a4bb547](https://github.com/JellyUX/Homepage/commit/a4bb5479ea8094e533015f29df6f9adcf80c1c1f))
* read the day from one time source and validate seasonal MM-dd dates ([49a2202](https://github.com/JellyUX/Homepage/commit/49a2202f3f0077bb8695625a172f92a4ad93a315))
* send each detail-item request once across detail-page modules ([050271c](https://github.com/JellyUX/Homepage/commit/050271c40ae47a92cf21a9c5dfc98a5d5b34b07f))
* share the detail-item request with the detail page watchlist button ([60577e3](https://github.com/JellyUX/Homepage/commit/60577e3e55a372eab654d77f424396a71f8a7fa1))
* show an error with a retry when a tab or a home section fails ([9b8a19a](https://github.com/JellyUX/Homepage/commit/9b8a19a882494c097696552c3ccb5e7a62d48434))
* show grey placeholders at once and drop the meta request from the home page ([eeed8f7](https://github.com/JellyUX/Homepage/commit/eeed8f78cbd8c88cb295c78abc249220097e0bd5))

## [2.11.0](https://github.com/JellyUX/Homepage/compare/v2.10.1...v2.11.0) (2026-10-12)

### Features

* warn administrators when Custom Tabs is installed alongside JellyUX ([f127165](https://github.com/JellyUX/Homepage/commit/f1271658f4589901c16f6bd74ba7fa38107cff1b))

### Bug Fixes

* number JellyUX tabs after their real pane position in the home view ([8380064](https://github.com/JellyUX/Homepage/commit/83800646fe5a474e2073e8896448f92f40a53712))
* read the native home sections from the native Jellyfin routes ([a293fd3](https://github.com/JellyUX/Homepage/commit/a293fd3dfc056815709a5938eddbc25944a6caf7))
* reload once when the browser serves a cached native home chunk ([bb39e6a](https://github.com/JellyUX/Homepage/commit/bb39e6a2f8cc4cd77e3d882c8e2341419275e9fa))

## [2.10.1](https://github.com/JellyUX/Homepage/compare/v2.10.0...v2.10.1) (2026-10-12)

### Bug Fixes

* build the plugin against the minimum supported Jellyfin ([bb3d47a](https://github.com/JellyUX/Homepage/commit/bb3d47a23b3a4344bf9b35786d3227a4cf4eef21))
* drop the CSS order set on home sections ([8cf0d7e](https://github.com/JellyUX/Homepage/commit/8cf0d7e8240b9a80842388806a80635998f567f3))
* fall back to native rendering when a patched chunk token is missing ([c6df508](https://github.com/JellyUX/Homepage/commit/c6df50818c6cf6ad9d7562badbcab883a99aee7a))

## [2.10.0](https://github.com/JellyUX/Homepage/compare/v2.9.2...v2.10.0) (2026-10-11)

### Features

* add a switch for each JellyUX client module ([acb9bd0](https://github.com/JellyUX/Homepage/commit/acb9bd0627d7c5e562a169150b59f9e4fb2b6965))

### Bug Fixes

* cap the progress bar at 50 episode chunks ([72cc730](https://github.com/JellyUX/Homepage/commit/72cc73031f3c31c740c4ebee19b25aa21fe2cbcf))
* inject only the scripts of enabled modules ([3472b5a](https://github.com/JellyUX/Homepage/commit/3472b5ace6a352b40c16062bd268e9ff134b26e9))
* load tab card images only when they come into view ([ebe8f03](https://github.com/JellyUX/Homepage/commit/ebe8f031668ee1e899d0d3527ae60b67c2fbbc41))
* serve client assets as immutable under a content hash ([759aae1](https://github.com/JellyUX/Homepage/commit/759aae1fb272d3adda3fd6684aba6325228a0c1b))
* stop detail-page modules from refetching on every DOM change ([2ce7624](https://github.com/JellyUX/Homepage/commit/2ce7624b7cd6a2fb1311170183ebd11634344354))
* stop the home lazy loader at the last page of sections ([b018ba2](https://github.com/JellyUX/Homepage/commit/b018ba29b56d910901a33cd8e8b38355d9e1d224))

## [2.9.2](https://github.com/JellyUX/Homepage/compare/v2.9.1...v2.9.2) (2026-10-11)

### Bug Fixes

* cache empty results of library-computed caches ([a4efdf7](https://github.com/JellyUX/Homepage/commit/a4efdf78e6bb5b571d525462119cb5f6fb27135d))
* clear scoring snapshots when the configuration is saved ([f2e8cea](https://github.com/JellyUX/Homepage/commit/f2e8cea0529b7c3d1abc433c5cfe6bfbdf01b26b))
* compute series progress from watched series only ([e321f36](https://github.com/JellyUX/Homepage/commit/e321f368055cbd28b91367e1c2457339d9236a07))
* describe what the session cache TTL actually controls ([66385cc](https://github.com/JellyUX/Homepage/commit/66385cc42ba99fadf0ef456a11130bb6433fe46d))
* expire cached home layouts a fixed time after they are built ([02de283](https://github.com/JellyUX/Homepage/commit/02de283cc7345f5d1746cb0296887b3cadfa0a60))
* find watched series through played episodes and date them by the latest one ([b91e9ff](https://github.com/JellyUX/Homepage/commit/b91e9ff225c022e9799309ae82bbd7dbfe64c192))
* keep each user's scoring snapshot for the whole day ([72cebad](https://github.com/JellyUX/Homepage/commit/72cebad95a88378b52c45e79035b034998da6821))
* keep parsed disk caches in memory between reads ([6373939](https://github.com/JellyUX/Homepage/commit/6373939cf08e1e2ba76904a96bee24743b923c22))
* keep the watchlist to movies and series and stop its page-load scan ([43fbb17](https://github.com/JellyUX/Homepage/commit/43fbb1794e299310a0b8dc72e22213258f9ca95a))
* keep TMDb to IMDb id mappings on disk ([16b9e57](https://github.com/JellyUX/Homepage/commit/16b9e5711b6ce9997a5da5778e8aeca10ce7136c))
* load ids or image-less entities where nothing else is read ([f9db7d1](https://github.com/JellyUX/Homepage/commit/f9db7d14bbd839b264878f128018a44ba7a35397))
* match TMDb items on the local library before asking TMDb ([26e048b](https://github.com/JellyUX/Homepage/commit/26e048b1170a03a964cabbcce137d475724d80c9))
* never block the home page on a scoring recompute ([7c3519f](https://github.com/JellyUX/Homepage/commit/7c3519f2868043b7a33e32dca0a86f48b3033efe))
* put the detail watchlist button on the visible page ([827a4d2](https://github.com/JellyUX/Homepage/commit/827a4d26442016acc3fa31112951535a31ffff93))
* read people of the 100 most recent titles only when scoring ([c4d0c34](https://github.com/JellyUX/Homepage/commit/c4d0c34cc0615eb66672ec12445405a696fdb15e))
* refresh a user's scoring after they finish or mark a title played ([9b5bd61](https://github.com/JellyUX/Homepage/commit/9b5bd61a90f7fc9885f4f6f5151ebde6b706df64))
* refresh stale TMDb caches after the server has started ([2e3f31a](https://github.com/JellyUX/Homepage/commit/2e3f31a339ce68089d2e508f63aa5e7e80e8e74c))
* refresh the collections index when a collection changes ([2fa1f75](https://github.com/JellyUX/Homepage/commit/2fa1f75534c197cb2e2d44cdd530c26782e60a4b))
* run scoring computations on dedicated threads ([a30e36e](https://github.com/JellyUX/Homepage/commit/a30e36ea12d054ffc30d2e4c0c0a028567e2749d))
* score a user's first access from 25 titles, then all 100 in the background ([a0190eb](https://github.com/JellyUX/Homepage/commit/a0190eb885ffdf4f6e39e4fed486ed9c9c44bb08))
* stop counting every match for home sections ([5f88ec3](https://github.com/JellyUX/Homepage/commit/5f88ec37f8eedb8eebb02364204ba22bc2a40eb3))

## [2.9.1](https://github.com/JellyUX/Homepage/compare/v2.9.0...v2.9.1) (2026-10-11)

### Bug Fixes

* apply user library rights to cached-id sections ([ab495c9](https://github.com/JellyUX/Homepage/commit/ab495c9199b42fef2480915095fcf3c9a420d62d))
* derive the userId of per-user endpoints from the caller's token ([d98e430](https://github.com/JellyUX/Homepage/commit/d98e430e941d27e0b70129a6c76bf504ce0bc415))
* give user configuration files their own schema version ([ff8f342](https://github.com/JellyUX/Homepage/commit/ff8f34204f6f1856baffe7f6933151feba1963b7))
* load plugin assets relative to the server BaseUrl ([561da80](https://github.com/JellyUX/Homepage/commit/561da80925caee6147df0cb92b3150ab821aec1c))
* pair each user override with a single home row ([153607f](https://github.com/JellyUX/Homepage/commit/153607f6e4d182e736a726ed16f6658efd318c0d))
* remove the external widget-pack DLL loader ([84b9ffa](https://github.com/JellyUX/Homepage/commit/84b9ffa7b0b2e8c7713eacbf930b18d9f09ba3bf))
* return an empty section when an admin widget value does not resolve ([0cf280a](https://github.com/JellyUX/Homepage/commit/0cf280a0433f6eafabbd8b5a23753a560b645b84))
* seed all native widgets on a fresh install ([8b400b6](https://github.com/JellyUX/Homepage/commit/8b400b63ec9ba2f167dc4bbe916893be83e0facc))

## [2.9.0](https://github.com/JellyUX/Homepage/compare/v2.8.0...v2.9.0) (2026-07-26)

### Features

* complete V3 feature set ([a368dcc](https://github.com/JellyUX/Homepage/commit/a368dccc1e2249111a8f7ab367afeade65629188))

## [2.8.0](https://github.com/JellyUX/Homepage/compare/v2.7.0...v2.8.0) (2026-07-26)

### Features

* add Recently Added Episodes widget ([1bf3f94](https://github.com/JellyUX/Homepage/commit/1bf3f9479cd5ccb3705f4ed5217d18f5c6325fbd))

## [2.7.0](https://github.com/JellyUX/Homepage/compare/v2.6.1...v2.7.0) (2026-07-26)

### Features

* add randomized selection to Because You Watched sections ([775144b](https://github.com/JellyUX/Homepage/commit/775144b9aeb90b2bc1a78134faac35e9ff4b96c4))
* add seasonal home screen widget with presets ([02e89db](https://github.com/JellyUX/Homepage/commit/02e89db4916b17b384595bea69cba6308425ab5d))

## [2.6.1](https://github.com/JellyUX/Homepage/compare/v2.6.0...v2.6.1) (2026-07-25)

### Bug Fixes

* remove unreliable JellyUX tab shortcuts feature ([7b4ca82](https://github.com/JellyUX/Homepage/commit/7b4ca820304416a72184d3d882b3b05cb29a639f))

## [2.6.0](https://github.com/JellyUX/Homepage/compare/v2.5.3...v2.6.0) (2026-07-25)

### Features

* add breadcrumb navigation ([104ff7f](https://github.com/JellyUX/Homepage/commit/104ff7f9c08e456952e9f75896a0f56863ef3e8e)), closes [#moviesTab](https://github.com/JellyUX/Homepage/issues/moviesTab)
* add JellyUX tab shortcuts to the navigation drawer ([b21259b](https://github.com/JellyUX/Homepage/commit/b21259b4c91fdaa56e7a04fec354389b169429b6))

## [2.5.3](https://github.com/JellyUX/Homepage/compare/v2.5.2...v2.5.3) (2026-07-23)

### Bug Fixes

* correct library infinite scroll after in-app navigation to the page ([c7247f7](https://github.com/JellyUX/Homepage/commit/c7247f7c0a82376baea01dd25c948264f198cf43))
* stamp the real release version onto the compiled assembly ([0858533](https://github.com/JellyUX/Homepage/commit/08585331b723e7cb36622dd1612674ae5aed4f01))

## [2.5.2](https://github.com/JellyUX/Homepage/compare/v2.5.1...v2.5.2) (2026-07-23)

### Bug Fixes

* align injected scroller cards with native sections via no-padding ([c45680c](https://github.com/JellyUX/Homepage/commit/c45680c130ab38f38376c82749ed06ee8419bc08))
* don't hide native pagination on library pages until cardBuilder is ready ([5cb56d7](https://github.com/JellyUX/Homepage/commit/5cb56d79971cad21b0345b1ecfc1139496472c36))

## [2.5.1](https://github.com/JellyUX/Homepage/compare/v2.5.0...v2.5.1) (2026-07-23)

### Bug Fixes

* match native section sizing for flattened seasons and Included In ([a6ea5a8](https://github.com/JellyUX/Homepage/commit/a6ea5a835a488af6fa9bc0d71a93c10060d29ac7))
* trigger library infinite scroll well before the literal page bottom ([50d7f89](https://github.com/JellyUX/Homepage/commit/50d7f89389dac99e2828978ec85e374762c2354b))

## [2.5.0](https://github.com/JellyUX/Homepage/compare/v2.4.1...v2.5.0) (2026-07-22)

### Features

* add infinite scroll to library pages and fix eager lazy-load fetch ([c4e5f35](https://github.com/JellyUX/Homepage/commit/c4e5f35533de504f0694457c72bc9b2e28bb1912))
* flatten single-season shows and show episodes on the series page ([908fc7d](https://github.com/JellyUX/Homepage/commit/908fc7dc8340171eb471a1453c5dc7ad42fa0155)), closes [#listChildrenCollapsible](https://github.com/JellyUX/Homepage/issues/listChildrenCollapsible) [#childrenCollapsible](https://github.com/JellyUX/Homepage/issues/childrenCollapsible)
* show parent collections on the details page and add collection sorting ([b62ee90](https://github.com/JellyUX/Homepage/commit/b62ee908703e3a1c49f9909eb584ed940be9b09b))

### Bug Fixes

* prevent duplicate sections and a resort race in Phase 7.1/7.2 scripts ([48123b7](https://github.com/JellyUX/Homepage/commit/48123b7e0a79a53535cee6b198f8ca76e75a8071))
* resolve BoxSet member resolution in the collections index ([0f3fe8f](https://github.com/JellyUX/Homepage/commit/0f3fe8ff60e5ee8728e42cc7f28457058baa6e5d))

## [2.4.1](https://github.com/JellyUX/Homepage/compare/v2.4.0...v2.4.1) (2026-07-22)

### Bug Fixes

* repair broken native-style sort dialog and center empty-state messages ([6cdc1aa](https://github.com/JellyUX/Homepage/commit/6cdc1aaf53def5e3cf19f914fc0027cb55c97139))

## [2.4.0](https://github.com/JellyUX/Homepage/compare/v2.3.2...v2.4.0) (2026-07-22)

### Features

* add native Watchlist widget to the home screen ([cf0d211](https://github.com/JellyUX/Homepage/commit/cf0d211d56639be9980c34d2e9500b3982a939bf))
* add Series Progress, Movie History, and Statistics views ([cbb9f09](https://github.com/JellyUX/Homepage/commit/cbb9f09b7343c5c33f16cc5a3d0b83addd190a07))
* add shared UI helpers (empty state, loading spinner, progress bar, stat card, native sort dialog) ([0308376](https://github.com/JellyUX/Homepage/commit/0308376e8fec0a1e2a74fb14bec5ddd25fdb3946))
* replace inline-styled controls with native-style sort dialogs and visual polish across all tabs ([1a96ce4](https://github.com/JellyUX/Homepage/commit/1a96ce463bc207c785e0bcd14fc571f64b9a046d)), closes [#00a4dc](https://github.com/JellyUX/Homepage/issues/00a4dc) [#00a4dc](https://github.com/JellyUX/Homepage/issues/00a4dc)

### Bug Fixes

* switch to IUserManager.GetUsers()/GetUsersIds() and align SDK versions ([7b70732](https://github.com/JellyUX/Homepage/commit/7b707326b77aa531dd169a8d2b6ada955d612047))

## [2.3.2](https://github.com/JellyUX/Homepage/compare/v2.3.1...v2.3.2) (2026-07-21)

### Bug Fixes

* show the watchlist button on the item detail page ([bc77bde](https://github.com/JellyUX/Homepage/commit/bc77bde2b3d6b3237cc7d1dd0883c3428a10bc8b))

## [2.3.1](https://github.com/JellyUX/Homepage/compare/v2.3.0...v2.3.1) (2026-07-21)

### Bug Fixes

* revert to setAttribute for the injected tab buttons' is attribute ([c059504](https://github.com/JellyUX/Homepage/commit/c05950472d73421f6c0846fe7386c92ef6b4ed57))

## [2.3.0](https://github.com/JellyUX/Homepage/compare/v2.2.0...v2.3.0) (2026-07-21)

### Features

* add watchlist toggle to the item detail page and the More menu ([fb9616f](https://github.com/JellyUX/Homepage/commit/fb9616ffb235a921ac57c0d864e610bab7719b74))

### Bug Fixes

* reliably switch to injected home tabs on the first click ([e4cad1f](https://github.com/JellyUX/Homepage/commit/e4cad1feb868517e76d4f0fef1b33fb2d297cd8d))
* render cover art in the Watchlist tab ([a23d1b9](https://github.com/JellyUX/Homepage/commit/a23d1b934c94c580a655587dbde88be3af8f22d5))

## [2.2.0](https://github.com/JellyUX/Homepage/compare/v2.1.1...v2.2.0) (2026-07-21)

### Features

* add Watchlist tab with server-side filtering and sorting ([d184bd0](https://github.com/JellyUX/Homepage/commit/d184bd0d51a705bad90b15d75c69d4854af02594))
* add watchlist toggle button to card overlays ([f67b81c](https://github.com/JellyUX/Homepage/commit/f67b81c700a8dc26488d321dde4b5cacfe7ff8ae))
* automatically remove watched items from the watchlist ([2d66853](https://github.com/JellyUX/Homepage/commit/2d668531532e388a8fb9cb03290f177a92e4a04a))

## [2.1.1](https://github.com/JellyUX/Homepage/compare/v2.1.0...v2.1.1) (2026-07-20)

### Bug Fixes

* use distinct ids for JellyUX tab buttons and content panes ([17cc702](https://github.com/JellyUX/Homepage/commit/17cc7025c30b65cc4370fdc1db9ad89f3de9897c))

## [2.1.0](https://github.com/JellyUX/Homepage/compare/v2.0.3...v2.1.0) (2026-07-20)

### Features

* add generic server-side caches for exhaustive watch-history views ([ee7095e](https://github.com/JellyUX/Homepage/commit/ee7095e107a24b212aaa1f13aaffb93a5d23aabe))
* add internal tab injection mechanism for Watchlist and related screens ([bece83e](https://github.com/JellyUX/Homepage/commit/bece83ef85cd10c3df640a4567b402a58515d243))

## [2.0.3](https://github.com/JellyUX/Homepage/compare/v2.0.2...v2.0.3) (2026-07-20)

### Bug Fixes

* trigger release for Phase 3 cleanup batch ([94b25de](https://github.com/JellyUX/Homepage/commit/94b25dee6d41dddbb39b2a519a55f28c42b13e9a))

## [2.0.2](https://github.com/JellyUX/Homepage/compare/v2.0.1...v2.0.2) (2026-07-19)

### Bug Fixes

* handle JSON deserialization errors explicitly in TMDbApiClient ([47f3314](https://github.com/JellyUX/Homepage/commit/47f33149cf43539b9eb4d7ff7aa7826d610e88e0))
* include series in Because You Watched scoring and recommendations ([a23b6ba](https://github.com/JellyUX/Homepage/commit/a23b6ba9a31a38cc6f821dad97161705c7ac87f0))
* reject concurrent Rewards cache refresh requests ([c39aa99](https://github.com/JellyUX/Homepage/commit/c39aa992ed204825aac46225a576a505a9cf115f))

## [2.0.1](https://github.com/JellyUX/Homepage/compare/v2.0.0...v2.0.1) (2026-07-19)

### Bug Fixes

* validate Wikidata Q-id format to prevent SPARQL injection ([5a6b236](https://github.com/JellyUX/Homepage/commit/5a6b236b7c95617fe946e4631417365f87dbc807))

## [2.0.0](https://github.com/JellyUX/Homepage/compare/v1.8.2...v2.0.0) (2026-07-11)

### ⚠ BREAKING CHANGES

* the Personalized widget configuration schema changed -- MaxInstances is no
longer read by the widget engine for Personalized rows, replaced by a per-row rank
(SchemaVersion 1->2, Plugin.MigrateConfiguration). Existing configurations are migrated
automatically on load; no manual action is required.

### Features

* complete V2 feature set ([d9f55bd](https://github.com/JellyUX/Homepage/commit/d9f55bd834a4425bc97c3adefc54451eab176f76))

## [1.8.2](https://github.com/JellyUX/Homepage/compare/v1.8.1...v1.8.2) (2026-07-10)

### Bug Fixes

* enable automatic gzip/deflate decompression on the Wikidata HTTP client ([73b972d](https://github.com/JellyUX/Homepage/commit/73b972d20e0a4aaa806e644ae5bb2d45d8b00c70))

## [1.8.1](https://github.com/JellyUX/Homepage/compare/v1.8.0...v1.8.1) (2026-07-10)

### Bug Fixes

* harden WikidataApiClient error handling and surface failure details ([ce19449](https://github.com/JellyUX/Homepage/commit/ce194492f14d630f32ab55855e1a3e12f47609cd))

## [1.8.0](https://github.com/JellyUX/Homepage/compare/v1.7.0...v1.8.0) (2026-07-10)

### Features

* add Rewards cache service with library cross-referencing ([6a11a8e](https://github.com/JellyUX/Homepage/commit/6a11a8e0a687088f7cc61837d864c24acefe54d0))
* add Rewards widget and admin configuration UI ([5386527](https://github.com/JellyUX/Homepage/commit/53865271aab312014b7f4c5d9a06ad8990b67597))
* add Wikidata SPARQL client for structured award data ([26867ab](https://github.com/JellyUX/Homepage/commit/26867abc3f3b842f9f2ab35a83f0b6be08b6ac6b))

## [1.7.0](https://github.com/JellyUX/Homepage/compare/v1.6.2...v1.7.0) (2026-07-09)

### Features

* expose ordered widget category names via GET /JuxHomepage/meta ([77246a2](https://github.com/JellyUX/Homepage/commit/77246a2f4f387683ad2d50a7f3d84c3a947ea922))

## [1.6.2](https://github.com/JellyUX/Homepage/compare/v1.6.1...v1.6.2) (2026-07-09)

### Bug Fixes

* register FileTransformation before the best-effort TMDb refresh at startup ([09184bd](https://github.com/JellyUX/Homepage/commit/09184bdc0b4b9bcadb50e0e382981cc5ebf48511))

## [1.6.1](https://github.com/JellyUX/Homepage/compare/v1.6.0...v1.6.1) (2026-07-08)

### Bug Fixes

* surface silent loadSections drift and unhandled TMDb status types ([0df27ca](https://github.com/JellyUX/Homepage/commit/0df27ca58abb4c3a0d23367ec5d095cedea1a492))

## [1.6.0](https://github.com/JellyUX/Homepage/compare/v1.5.1...v1.6.0) (2026-07-08)

### Features

* compute per-row rank for Personalized widgets, replacing MaxInstances fan-out ([bb89e54](https://github.com/JellyUX/Homepage/commit/bb89e544649c48931521a2150097b53530288d7c))
* migrate existing MaxInstances configuration into independent rows ([833686a](https://github.com/JellyUX/Homepage/commit/833686a830c118d0f16b0a790910f3b735344dfd))
* update admin UI for the Personalized rank model ([5e46eec](https://github.com/JellyUX/Homepage/commit/5e46eec41e8436514eb71f8e7f0097c33ba4331d))

## [1.5.1](https://github.com/JellyUX/Homepage/compare/v1.5.0...v1.5.1) (2026-07-07)

### Bug Fixes

* move plugin data directories out of Jellyfin's scanned plugins tree ([96f0a76](https://github.com/JellyUX/Homepage/commit/96f0a761d777d9e95c382605c4269e78eb0bb4ff))

## [1.5.0](https://github.com/JellyUX/Homepage/compare/v1.4.0...v1.5.0) (2026-07-07)

### Features

* surface external widget-pack load failures in the admin config page ([0a1548a](https://github.com/JellyUX/Homepage/commit/0a1548a631dd30d4da101083f9821fa8c044f7bc))

### Bug Fixes

* scope external widget-pack loading to a dedicated folder with actionable errors ([479f748](https://github.com/JellyUX/Homepage/commit/479f74824227ee14e5ffd525ebb19a5d47d2146c))

## [1.4.0](https://github.com/JellyUX/Homepage/compare/v1.3.1...v1.4.0) (2026-07-06)

### Features

* log unresolved cached library items in ConnectedWidgetBase ([e0ac15c](https://github.com/JellyUX/Homepage/commit/e0ac15cf68d248d1eb847309896409068a0c480d))

### Bug Fixes

* improve logging context and minor code quality cleanups ([77f3328](https://github.com/JellyUX/Homepage/commit/77f332851feca5a63212248a35c8de4a982509fc))

## [1.3.1](https://github.com/JellyUX/Homepage/compare/v1.3.0...v1.3.1) (2026-07-06)

### Bug Fixes

* log when a manual TMDb refresh request is rejected as already in progress ([3413211](https://github.com/JellyUX/Homepage/commit/3413211dee7f5d21736bc553ade41390ee38cf46))

## [1.3.0](https://github.com/JellyUX/Homepage/compare/v1.2.0...v1.3.0) (2026-07-06)

### Features

* add circuit breaker to TMDb HTTP client for sustained outages ([f0f39ce](https://github.com/JellyUX/Homepage/commit/f0f39cee08ff609373a7dd92bcb020e539f0a805))

### Bug Fixes

* make Top Rated vote count threshold configurable via discover ([7007a3c](https://github.com/JellyUX/Homepage/commit/7007a3c66dafb041712e8f6a5ab2000bbd34e481))
* reject concurrent manual TMDb refresh requests ([8a18671](https://github.com/JellyUX/Homepage/commit/8a18671f9364873c17906ebc0288065e8f058b41))

## [1.2.0](https://github.com/JellyUX/Homepage/compare/v1.1.0...v1.2.0) (2026-07-06)

### Features

* introduce IFileSystem abstraction for testable file access ([7e9fca9](https://github.com/JellyUX/Homepage/commit/7e9fca920319f7325727a8bd33de0b553e9f4a8f))

## [1.1.0](https://github.com/JellyUX/Homepage/compare/v1.0.2...v1.1.0) (2026-07-06)

### Features

* add SchemaVersion field and migration hook to configuration models ([18b72bd](https://github.com/JellyUX/Homepage/commit/18b72bd354af70d7ff9c96d9b33fc9e8f9ccef04))

### Bug Fixes

* validate configuration on load, not only on admin save ([383a8ef](https://github.com/JellyUX/Homepage/commit/383a8ef6c97596cadfedfda84fd8722996aa9a09))
* write user configuration atomically to avoid partial writes on crash ([62959c9](https://github.com/JellyUX/Homepage/commit/62959c9c88728613e51b7cf87dcbb313888f18fe))

## [1.0.2](https://github.com/JellyUX/Homepage/compare/v1.0.1...v1.0.2) (2026-07-06)

### Bug Fixes

* fall back to native rendering on any error inside the spliced loadSections fragment ([ecf2b8c](https://github.com/JellyUX/Homepage/commit/ecf2b8c5e5a49916cf7b2c9071fe36d53e46e9d1))
* guard reflective FileTransformation invocation with explicit error handling ([1aec924](https://github.com/JellyUX/Homepage/commit/1aec92472c8e58f126fcd34d5fbdb2b9c635f530))
* prevent IDOR by validating userId against the authenticated identity ([ca4ca4e](https://github.com/JellyUX/Homepage/commit/ca4ca4ec806cba6fbe44176f8da3f09d65b77724))

## [1.0.1](https://github.com/JellyUX/Homepage/compare/v1.0.0...v1.0.1) (2026-07-05)

### Bug Fixes

* replace plugin icon ([b0b8c56](https://github.com/JellyUX/Homepage/commit/b0b8c56ff865e380dbb71e0b8815e42f0dfde7e0))

## [1.0.0](https://github.com/JellyUX/Homepage/compare/v0.13.1...v1.0.0) (2026-07-04)

### ⚠ BREAKING CHANGES

* initial stable release, API surface is now stable

### Features

* complete V1 feature set ([27222c2](https://github.com/JellyUX/Homepage/commit/27222c247f4d4c25c5712445248ab233beae25c3))

## [0.13.1](https://github.com/JellyUX/Homepage/compare/v0.13.0...v0.13.1) (2026-07-04)

### Bug Fixes

* ensure BREAKING CHANGE commits trigger a major release ([7a28bf0](https://github.com/JellyUX/Homepage/commit/7a28bf092868ae28ec0020035220f7245ca84330))

## [0.13.0](https://github.com/JellyUX/Homepage/compare/v0.12.1...v0.13.0) (2026-07-04)

### Features

* enable JellyUX home rendering inside native shell clients ([9c0ac77](https://github.com/JellyUX/Homepage/commit/9c0ac7728e447bafa247fefa28ac0cac0072bbb3))

## [0.12.1](https://github.com/JellyUX/Homepage/compare/v0.12.0...v0.12.1) (2026-07-04)

### Bug Fixes

* improve error handling and logging robustness ([4e2d3c2](https://github.com/JellyUX/Homepage/commit/4e2d3c220a6781e81821858a8fdc589e190ed3d6))

## [0.12.0](https://github.com/JellyUX/Homepage/compare/v0.11.2...v0.12.0) (2026-07-03)

### Features

* add French and English language files ([3b114b2](https://github.com/JellyUX/Homepage/commit/3b114b20d3bc6b9889e7ce849add3a0ffaec2b24))
* add localization service with JSON language files ([c7494b2](https://github.com/JellyUX/Homepage/commit/c7494b226bdb94ce23d8f467beba1cb6aac7e234))
* apply i18n to all widgets and admin UI ([b4ffec1](https://github.com/JellyUX/Homepage/commit/b4ffec175a30a8a7970bcba87439fa503fb1670f))

## [0.11.2](https://github.com/JellyUX/Homepage/compare/v0.11.1...v0.11.2) (2026-07-03)

### Bug Fixes

* deduplicate TMDb list items by id before caching ([28ce003](https://github.com/JellyUX/Homepage/commit/28ce00367ca00002765357f74ff8380d51a72b19))
* remove Upcoming Movies widget (unusable in the Connected model, never matches local library) ([a492557](https://github.com/JellyUX/Homepage/commit/a492557f9c2813bccf5af9f9373d764024608b9a))

## [0.11.1](https://github.com/JellyUX/Homepage/compare/v0.11.0...v0.11.1) (2026-07-02)

### Bug Fixes

* broaden On TV widget results using tv/on_the_air instead of tv/airing_today ([74543a3](https://github.com/JellyUX/Homepage/commit/74543a34a3746fb6c89c8b9474db27bca7962945))
* stop background TMDb status poll from wiping unsaved Pages/Region edits ([5dd8c0a](https://github.com/JellyUX/Homepage/commit/5dd8c0a83e67903790e4a27d2fcebb7f2d5b997b))

## [0.11.0](https://github.com/JellyUX/Homepage/compare/v0.10.1...v0.11.0) (2026-07-02)

### Features

* add configurable pagination to TMDb list fetches ([f1868e1](https://github.com/JellyUX/Homepage/commit/f1868e14532babaaa6d8b0070a2d12911441548a))
* add customizable DiscoverMoviesWidget with TMDb autocomplete ([24d9db7](https://github.com/JellyUX/Homepage/commit/24d9db75f3ce50f712bfdf0daed425d7c048d64a))
* add TopRatedMoviesWidget, TopRatedShowsWidget, and NowPlayingMoviesWidget ([3b86684](https://github.com/JellyUX/Homepage/commit/3b866845efc1bc514c3978e0d129683f8e280e8d))

### Bug Fixes

* match widget config row by instance value in on-demand section fetch ([bb9261d](https://github.com/JellyUX/Homepage/commit/bb9261dd38d0bd5bbe6552299dc9b98e90dfcf62))

## [0.10.1](https://github.com/JellyUX/Homepage/compare/v0.10.0...v0.10.1) (2026-07-02)

### Bug Fixes

* preserve existing TMDb cache instead of overwriting with an empty result ([7d148fb](https://github.com/JellyUX/Homepage/commit/7d148fb30146675d023ec018846e318b59a83854))

## [0.10.0](https://github.com/JellyUX/Homepage/compare/v0.9.1...v0.10.0) (2026-07-02)

### Features

* add TMDb refresh status and manual trigger in admin UI ([557a5ff](https://github.com/JellyUX/Homepage/commit/557a5ffe008085b8304c8c0dd657705b9651337d))
* add TrendingMoviesWidget ([3386e63](https://github.com/JellyUX/Homepage/commit/3386e635ed0f09806147f9ccab6be0b999740ddf))
* add TrendingShowsWidget, AiringTodayShowsWidget, UpcomingMoviesWidget ([4da93dc](https://github.com/JellyUX/Homepage/commit/4da93dc089022727631e8b3d6dfccda25929aaa2))

## [0.9.1](https://github.com/JellyUX/Homepage/compare/v0.9.0...v0.9.1) (2026-07-02)

### Bug Fixes

* log explicit per-type item and library-match counts on TMDb refresh ([02faa10](https://github.com/JellyUX/Homepage/commit/02faa1011c92a5838e69d21a13a0c822922c40c0))

## [0.9.0](https://github.com/JellyUX/Homepage/compare/v0.8.0...v0.9.0) (2026-07-02)

### Features

* add TMDb cache service with library cross-referencing ([0bea103](https://github.com/JellyUX/Homepage/commit/0bea103046ce0269333f34566c4a5e2fb6eccfa3))
* add TMDb daily refresh scheduled task ([a35b023](https://github.com/JellyUX/Homepage/commit/a35b0234bc59a16164989ae95691c54e0ae44e49))
* add TMDb HTTP client with error handling ([a8e5496](https://github.com/JellyUX/Homepage/commit/a8e54962271cc167abde34103436fc6210363d93))

## [0.8.0](https://github.com/JellyUX/Homepage/compare/v0.7.1...v0.8.0) (2026-07-01)

### Features

* add BecauseYouWatchedWidget ([65843dc](https://github.com/JellyUX/Homepage/commit/65843dcb430fec9ec8c1cfa6cef728f70fd34561))
* add FavoriteActorWidget and FavoriteDirectorWidget ([caa693f](https://github.com/JellyUX/Homepage/commit/caa693fbbeac2b6ab4876ea7a88f0d5176798102))
* add PersonalizedWidget base class and FavoriteGenreWidget ([2744341](https://github.com/JellyUX/Homepage/commit/27443413cfb9482e06107f0c4cf762968977d821))
* add ScoringService for user preference analysis ([a5a85f0](https://github.com/JellyUX/Homepage/commit/a5a85f051296bc0152e6cda1b5523ed810a55c43))
* emit one descriptor per widget instance from CreateInstances fan-out ([4b0bac6](https://github.com/JellyUX/Homepage/commit/4b0bac69cc4d1a6251a2e3287555218eb25a2134))
* register personalized widgets and add management UI ([a73bdcd](https://github.com/JellyUX/Homepage/commit/a73bdcd2a5f833726ee41cede2ebd96f9e9ff44e))

## [0.7.1](https://github.com/JellyUX/Homepage/compare/v0.7.0...v0.7.1) (2026-07-01)

### Bug Fixes

* add search-as-you-type autocomplete and restore collection label on reload ([57a9a74](https://github.com/JellyUX/Homepage/commit/57a9a740cdd08a8b752587e6c3b7c0791364c96c))
* resolve collection items via BoxSet linked children instead of AncestorIds ([43a2d28](https://github.com/JellyUX/Homepage/commit/43a2d28142cc9a70ccc08209f7d5488f3af02b7a))

## [0.7.0](https://github.com/JellyUX/Homepage/compare/v0.6.2...v0.7.0) (2026-07-01)

### Features

* add ActorWidget and DirectorWidget ([430fdcf](https://github.com/JellyUX/Homepage/commit/430fdcf32af9e611fd9d66e23b81325bb211dd8d))
* add admin widget management UI with value autocomplete ([276c952](https://github.com/JellyUX/Homepage/commit/276c952357e6f456abad41fc69a57438edecb098))
* add AdminWidget base class with library value provider ([b77fa9e](https://github.com/JellyUX/Homepage/commit/b77fa9ea18ee80e80c9a2aa5fc7d6e19311c62d9))
* add GenreWidget ([8a0b896](https://github.com/JellyUX/Homepage/commit/8a0b896855a4c4ac72b69e842b3d49dbc92d5efc))
* add StudioWidget, CollectionWidget, TagWidget, YearWidget ([8b9ac85](https://github.com/JellyUX/Homepage/commit/8b9ac85ff3300baa4531494a93cc12f217d3888e))
* add widget values endpoint for admin autocomplete ([d85b2a2](https://github.com/JellyUX/Homepage/commit/d85b2a2a066e7c97e32b7a35481ab830f292cefe))
* propagate per-instance AdditionalData through widget layout ([62a76dc](https://github.com/JellyUX/Homepage/commit/62a76dc98dd6eaeb7fcb6af3a4bbb684c96e2a05))

## [0.6.2](https://github.com/JellyUX/Homepage/compare/v0.6.1...v0.6.2) (2026-06-30)

### Bug Fixes

* strip remaining is=emby-* attributes to silence webcomponents polyfill errors ([76c18d3](https://github.com/JellyUX/Homepage/commit/76c18d39bf9b7e642a6df4ac5fddfbd38d24291b))

## [0.6.1](https://github.com/JellyUX/Homepage/compare/v0.6.0...v0.6.1) (2026-06-30)

### Bug Fixes

* remove is=emby-checkbox to prevent htmlFor error in webcomponents polyfill ([199844a](https://github.com/JellyUX/Homepage/commit/199844a9bc584d7ecd4624acfa7ca3e2b01a69c0))

## [0.6.0](https://github.com/JellyUX/Homepage/compare/v0.5.1...v0.6.0) (2026-06-30)

### Features

* add admin configuration page with widget management UI ([754b793](https://github.com/JellyUX/Homepage/commit/754b793708611b236a27a38a578b2ecaecdca9da))
* invalidate session cache when configuration changes ([46df34e](https://github.com/JellyUX/Homepage/commit/46df34e31dc5dd46468dd287f3b4900278d2d7ba))

## [0.5.1](https://github.com/JellyUX/Homepage/compare/v0.5.0...v0.5.1) (2026-06-30)

### Bug Fixes

* resolve broken see-all links for recently-added sections ([5e6ec17](https://github.com/JellyUX/Homepage/commit/5e6ec173d26edc4ea3c60dad92f33b1b21da7a11))

## [0.5.0](https://github.com/JellyUX/Homepage/compare/v0.4.0...v0.5.0) (2026-06-30)

### Features

* add client detection and JellyfinAPI global attachment ([cad02fc](https://github.com/JellyUX/Homepage/commit/cad02fcf622af8f27582f0d9db194093c7a37894))
* implement loadSections override with API-driven widget rendering ([961fda5](https://github.com/JellyUX/Homepage/commit/961fda53431e5d3e2bfcce416b5c5c0e87e2bbb4))

## [0.4.0](https://github.com/JellyUX/Homepage/compare/v0.3.1...v0.4.0) (2026-06-29)

### Features

* add ContinueWatchingWidget ([fd73acd](https://github.com/JellyUX/Homepage/commit/fd73acd6a8591dce3fb7f6e5c957efbd68833bc5))
* add MyMediaWidget ([04626ed](https://github.com/JellyUX/Homepage/commit/04626ed3e80580057a0107c5a58b7d7ffa170a0b))
* add NativeWidgetBase shared base class for native widgets ([68a41e4](https://github.com/JellyUX/Homepage/commit/68a41e4a4c8d45a19bd5db3c10f4944ebe9b51b4))
* add NextUpWidget ([3db6221](https://github.com/JellyUX/Homepage/commit/3db6221af8dc2fdab4a81ba4c84da364adb19576))
* add RecentlyAddedMoviesWidget and RecentlyAddedShowsWidget ([2f3bd63](https://github.com/JellyUX/Homepage/commit/2f3bd63833a2f9cf854cb158dfdcc12c105e3140))
* register native widgets with default configuration ([594df9f](https://github.com/JellyUX/Homepage/commit/594df9fecb6a81bb7a8ce53cf13490569b561996))

## [0.3.1](https://github.com/JellyUX/Homepage/compare/v0.3.0...v0.3.1) (2026-06-29)

### Bug Fixes

* replace Dictionary ExtraParams with WidgetExtraParam array for XmlSerializer compatibility ([ed67721](https://github.com/JellyUX/Homepage/commit/ed677215aa319d8b0f37624b5914ea9b44c63eb1))

## [0.3.0](https://github.com/JellyUX/Homepage/compare/v0.2.0...v0.3.0) (2026-06-29)

### Features

* add API endpoints for sections, items and configuration ([8222a75](https://github.com/JellyUX/Homepage/commit/8222a75443d19c2ef380ca0895b8deee772f6f41))
* add complete plugin and user configuration models ([891de7c](https://github.com/JellyUX/Homepage/commit/891de7c7c73d4de6724939ac253464656a893e25))
* add widget engine core interfaces and models ([f42bece](https://github.com/JellyUX/Homepage/commit/f42bece0dba534cfdde3ca932ef610d49345b9c7))
* add widget registry with external DLL discovery ([4703498](https://github.com/JellyUX/Homepage/commit/47034986986fcdf06ac9952bd6714c52049c25b8))
* add widget service with session cache and MinItems filtering ([27d226a](https://github.com/JellyUX/Homepage/commit/27d226a85648d85d3cfe5478d0107fdaa8ab74d1))

## [0.2.0](https://github.com/JellyUX/Homepage/compare/v0.1.1...v0.2.0) (2026-06-28)

### Features

* add controller endpoints for web resources and meta ([47df8a9](https://github.com/JellyUX/Homepage/commit/47df8a910bf7feac8e5679c8570f4f643f63fb94))
* add embedded web resource placeholders ([8721595](https://github.com/JellyUX/Homepage/commit/8721595000deb0aba5f20bc9e245010bdeec0bd4))
* add FileTransformation detector with explicit error on missing dependency ([55afd38](https://github.com/JellyUX/Homepage/commit/55afd3876d45d250edc3f38e0a2e63e52f76e361))
* inject CSS and JS into index.html via FileTransformation ([6ca0f74](https://github.com/JellyUX/Homepage/commit/6ca0f7406af0829d4e95ac5689678710b73d7dd5))

## [0.1.1](https://github.com/JellyUX/Homepage/compare/v0.1.0...v0.1.1) (2026-06-28)

### Bug Fixes

* correct sourceUrl in manifest and plugin-url in release workflow ([9a3769a](https://github.com/JellyUX/Homepage/commit/9a3769af4d9969023e254ac67a892c752d65c5ad))
* remove stale task reference comment from PluginServiceRegistrator ([0442ed2](https://github.com/JellyUX/Homepage/commit/0442ed24f1fc02bba2945f3e091026830ffa4936))

# Changelog

<!-- Entries above this line are generated automatically by semantic-release. -->

## [0.1.0] - 2026-06-28

### Added

- .NET 9 solution (`JellyUX-Homepage.sln`) and `Jellyfin.Plugin.JuxHomepage` project (net9.0, Jellyfin 10.11 NuGet packages)
- `Plugin.cs` - plugin entry point inheriting `BasePlugin<PluginConfiguration>` (GUID, Name, Description)
- `PluginConfiguration.cs` - empty configuration class, to be populated in Phase 3
- `PluginServiceRegistrator.cs` - DI service registrator stub implementing `IPluginServiceRegistrator`
- `.gitignore` exceptions for `src/` (source files tracked, `bin/` and `obj/` ignored)
- GitHub Actions CI workflow (`build.yml`) with conditional guard (no-op until Phase 1 adds a .sln)
- GitHub Actions release workflow (`release.yml`) using JPRM for plugin packaging and MD5 checksum
- `build.yaml` - JPRM plugin metadata (GUID: 3adf1f1f-1541-4e47-b9e3-34d2d2968af6, targetAbi 10.11.0.0, net9.0)
- `manifest.json` - initial Jellyfin plugin repository manifest (empty versions, filled by release workflow)
- `README.md` - project overview, installation instructions, widget table, compatibility notes
- `CONTRIBUTING.md` - development setup, code conventions, No AI Slope design rules, widget contribution guide
- `LICENSE` - GNU General Public License v3.0
