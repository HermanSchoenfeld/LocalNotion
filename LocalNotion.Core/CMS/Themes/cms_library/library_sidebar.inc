<aside class="ln-library-sidebar" aria-label="Topics">
    <div class="ln-library-drawer-head">
        <span>{library_title}</span>
        <button type="button" class="ln-library-drawer-close" aria-label="Close topics">
            <svg xmlns="http://www.w3.org/2000/svg" width="20" height="20" fill="currentColor" viewBox="0 0 16 16" aria-hidden="true">
                <path d="M2.146 2.854a.5.5 0 1 1 .708-.708L8 7.293l5.146-5.147a.5.5 0 0 1 .708.708L8.707 8l5.147 5.146a.5.5 0 0 1-.708.708L8 8.707l-5.146 5.147a.5.5 0 0 1-.708-.708L7.293 8z" />
            </svg>
        </button>
    </div>
    <form class="ln-library-search" role="search">
        <div class="ln-library-search-box">
            <input type="search" name="search" placeholder="Search" aria-label="Search {library_title}">
            <button type="submit" aria-label="Search with Google">
                <svg xmlns="http://www.w3.org/2000/svg" width="15" height="15" fill="currentColor" viewBox="0 0 16 16" aria-hidden="true">
                    <path d="M11.742 10.344a6.5 6.5 0 1 0-1.397 1.398h-.001q.044.06.098.115l3.85 3.85a1 1 0 0 0 1.415-1.414l-3.85-3.85a1 1 0 0 0-.115-.1zM12 6.5a5.5 5.5 0 1 1-11 0 5.5 5.5 0 0 1 11 0" />
                </svg>
            </button>
        </div>
    </form>
    <nav class="ln-library-tree" aria-label="Topic hierarchy">
        {navigation}
    </nav>
</aside>
