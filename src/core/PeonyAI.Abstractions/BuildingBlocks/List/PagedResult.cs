// Copyright (c) ShuaiHua Du. All rights reserved.

namespace PeonyAI;

/// <summary>
/// 表示按页返回的一组查询结果，同时附带总数和翻页信息。
/// </summary>
/// <typeparam name="T">列表中单条数据的类型。</typeparam>
/// <param name="items">当前页的数据列表，不能为 <see langword="null"/>。</param>
/// <param name="totalCount">符合条件的全部记录数，不能小于 0。</param>
/// <param name="pageNumber">当前页码，从 1 开始。</param>
/// <param name="pageSize">每页最多显示的条数，至少为 1。</param>
public sealed class PagedResult<T>(IReadOnlyList<T> items, int totalCount, int pageNumber, int pageSize)
{
    /// <summary>
    /// 获取当前页的数据列表。
    /// </summary>
    public IReadOnlyList<T> Items { get; } = items ?? throw new ArgumentNullException(nameof(items));

    /// <summary>
    /// 获取符合条件的全部记录数。
    /// </summary>
    public int TotalCount { get; } = totalCount >= 0
        ? totalCount
        : throw new ArgumentOutOfRangeException(nameof(totalCount), totalCount, "Total count must be non-negative.");

    /// <summary>
    /// 获取当前页码（从 1 开始）。
    /// </summary>
    public int PageNumber { get; } = pageNumber >= 1
        ? pageNumber
        : throw new ArgumentOutOfRangeException(nameof(pageNumber), pageNumber, "Page number must be at least 1.");

    /// <summary>
    /// 获取每页最多显示的条数。
    /// </summary>
    public int PageSize { get; } = pageSize >= 1
        ? pageSize
        : throw new ArgumentOutOfRangeException(nameof(pageSize), pageSize, "Page size must be at least 1.");

    /// <summary>
    /// 获取总页数；没有记录时返回 0。
    /// </summary>
    public int TotalPages => this.TotalCount == 0 ? 0 : (int)Math.Ceiling(this.TotalCount / (double)this.PageSize);

    /// <summary>
    /// 获取当前页之前是否还有上一页。
    /// </summary>
    public bool HasPreviousPage => this.PageNumber > 1;

    /// <summary>
    /// 获取当前页之后是否还有下一页。
    /// </summary>
    public bool HasNextPage => this.PageNumber < this.TotalPages;
}
